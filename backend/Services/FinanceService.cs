using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using SmartCommute.Server.Data;
using SmartCommute.Server.Models;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Services;

public record FinanceListFilter(Guid? BusId, Guid? TripId, string? Kind, DateOnly? From, DateOnly? To, string Sort, int Page, int PageSize);

// Fuel purchases, operating expenses, manual revenue and the money report of a bus owner's own buses.
//
// Every method takes the signed-in user's id and works only inside that user's approved transport company: a bus,
// trip or record of another company looks exactly like one that does not exist (404). A trip can be linked only when
// the bus's linked driver drove it (Fleet tracking → driver link), so expenses always land on the right bus.
public class FinanceService(AppDbContext db, IPrivateDocumentStore store, IOptions<DriverVerificationOptions> options)
{
    public const string BusNotFound = "Bus not found.";
    public const string TripNotFound = "Trip not found for this bus.";
    public const string RecordNotFound = "Record not found.";

    private int MaxReceiptBytes => options.Value.MaxImageBytes;

    public Task<Guid?> OwnerIdAsync(Guid userId) => db.TransportOwners.AsNoTracking()
        .Where(o => o.UserId == userId && o.VerificationStatus == TransportOwnerStatus.Approved)
        .Select(o => (Guid?)o.Id).FirstOrDefaultAsync();

    private static DateOnly DhakaDay(DateTime utc) => DateOnly.FromDateTime(DhakaTime.FromUtc(utc));
    public static DateOnly Today(DateTime utcNow) => DhakaDay(utcNow);
    private static DateTime DayStartUtc(DateOnly day) => DhakaTime.ToUtc(day.ToDateTime(TimeOnly.MinValue));

    // ---- Buses and trips (for the forms) ----

    public async Task<List<FinanceBusOption>?> BusesAsync(Guid userId)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId) return null;
        return await db.OwnerBuses.AsNoTracking().Where(b => b.TransportOwnerId == ownerId && b.DeletedAt == null)
            .OrderBy(b => b.RegistrationNumber)
            .Select(b => new FinanceBusOption(b.Id, b.RegistrationNumber, b.Status,
                b.AssignedDriverId != null && b.DriverLinkStatus == OwnerBusDriverLinkStatus.Accepted))
            .ToListAsync();
    }

    // The trips that can be linked to records of this bus: those its linked driver drove since the link was accepted,
    // plus trips earlier records of this bus already point at. Newest first.
    public async Task<List<FinanceTripView>?> TripsAsync(Guid userId, Guid busId, DateOnly? from, DateOnly? to)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId) return null;
        var bus = await db.OwnerBuses.AsNoTracking().FirstOrDefaultAsync(b => b.Id == busId && b.TransportOwnerId == ownerId && b.DeletedAt == null);
        if (bus is null) return null;
        var ids = await LinkedTripIdsAsync(bus.Id);
        var linked = bus.AssignedDriverId is not null && bus.DriverLinkStatus == OwnerBusDriverLinkStatus.Accepted && bus.DriverLinkAcceptedAt is not null;
        var driverId = linked ? bus.AssignedDriverId!.Value : Guid.Empty;
        var sinceDay = linked ? DhakaDay(bus.DriverLinkAcceptedAt!.Value) : DateOnly.MaxValue;
        var query = db.DriverTrips.AsNoTracking().Include(t => t.Bus).Where(t => ids.Contains(t.Id)
            || (linked && t.DriverId == driverId && t.Status != DriverTripStatus.Cancelled && t.ScheduleDate >= sinceDay));
        if (from is not null) query = query.Where(t => t.ScheduleDate >= from);
        if (to is not null) query = query.Where(t => t.ScheduleDate <= to);
        var trips = await query.OrderByDescending(t => t.ScheduleDate).ThenByDescending(t => t.ScheduledDeparture).Take(200).ToListAsync();
        return trips.Select(FinanceTripView.From).ToList();
    }

    private async Task<List<Guid>> LinkedTripIdsAsync(Guid busId) =>
        await db.FuelExpenses.Where(f => f.OwnerBusId == busId && f.TripId != null).Select(f => f.TripId!.Value)
            .Union(db.OperatingExpenses.Where(e => e.OwnerBusId == busId && e.TripId != null).Select(e => e.TripId!.Value))
            .Union(db.RevenueEntries.Where(r => r.OwnerBusId == busId && r.TripId != null).Select(r => r.TripId!.Value))
            .ToListAsync();

    // The bus (of this company) and, when given, a trip it may be linked to. keepTripId: the trip the record is
    // already linked to, which stays allowed even if the driver has changed since.
    private async Task<(OwnerBus? Bus, string? Problem, int Status)> CheckBusAndTripAsync(Guid ownerId, Guid busId, Guid? tripId, Guid? keepTripId)
    {
        var bus = await db.OwnerBuses.AsNoTracking().FirstOrDefaultAsync(b => b.Id == busId && b.TransportOwnerId == ownerId && b.DeletedAt == null);
        if (bus is null) return (null, BusNotFound, StatusCodes.Status404NotFound);
        if (tripId is null || tripId == keepTripId) return (bus, null, 200);
        var trip = await db.DriverTrips.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tripId);
        var drivenByLinkedDriver = trip is not null && bus.AssignedDriverId == trip.DriverId && bus.DriverLinkStatus == OwnerBusDriverLinkStatus.Accepted
            && bus.DriverLinkAcceptedAt is { } accepted && trip.ScheduleDate >= DateOnly.FromDateTime(DhakaTime.FromUtc(accepted));
        var linkedBefore = trip is not null && (await LinkedTripIdsAsync(bus.Id)).Contains(trip.Id);
        if (trip is null || !(drivenByLinkedDriver || linkedBefore)) return (null, TripNotFound, StatusCodes.Status404NotFound);
        if (trip.Status == DriverTripStatus.Cancelled) return (null, "This trip was cancelled. Choose another trip, or leave the trip empty.", StatusCodes.Status400BadRequest);
        return (bus, null, 200);
    }

    // ---- Fuel ----

    public async Task<(List<FuelExpenseView> Items, int Total, decimal Sum)?> FuelListAsync(Guid userId, FinanceListFilter f)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId) return null;
        var q = db.FuelExpenses.AsNoTracking().Where(x => x.TransportOwnerId == ownerId);
        if (f.BusId is { } bus) q = q.Where(x => x.OwnerBusId == bus);
        if (f.TripId is { } trip) q = q.Where(x => x.TripId == trip);
        if (!string.IsNullOrEmpty(f.Kind)) q = q.Where(x => x.FuelType == f.Kind);
        if (f.From is { } from) { var start = DayStartUtc(from); q = q.Where(x => x.PurchasedAt >= start); }
        if (f.To is { } to) { var end = DayStartUtc(to.AddDays(1)); q = q.Where(x => x.PurchasedAt < end); }
        var total = await q.CountAsync();
        var sum = total == 0 ? 0 : await q.SumAsync(x => x.TotalAmount);
        q = f.Sort switch
        {
            "date_asc" => q.OrderBy(x => x.PurchasedAt),
            "amount_desc" => q.OrderByDescending(x => x.TotalAmount).ThenByDescending(x => x.PurchasedAt),
            "amount_asc" => q.OrderBy(x => x.TotalAmount).ThenByDescending(x => x.PurchasedAt),
            _ => q.OrderByDescending(x => x.PurchasedAt).ThenByDescending(x => x.CreatedAt),
        };
        var items = await q.Include(x => x.OwnerBus).Include(x => x.Trip).Skip((f.Page - 1) * f.PageSize).Take(f.PageSize).ToListAsync();
        return (items.Select(FuelExpenseView.From).ToList(), total, sum);
    }

    public async Task<FuelExpense?> FuelAsync(Guid userId, Guid id)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId) return null;
        return await db.FuelExpenses.AsNoTracking().Include(x => x.OwnerBus).Include(x => x.Trip)
            .FirstOrDefaultAsync(x => x.Id == id && x.TransportOwnerId == ownerId);
    }

    public async Task<ServiceResult<FuelExpenseView>> SaveFuelAsync(Guid userId, Guid? id, FuelExpenseRequest r, DateTime now)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId) return ServiceResult<FuelExpenseView>.Forbidden();
        var fuelType = r.FuelType?.Trim().ToUpperInvariant();
        var unit = r.Unit?.Trim().ToUpperInvariant();
        if (FinanceRules.Fuel(fuelType, unit, r.Quantity, r.UnitPrice, r.StationName, r.Notes) is { } problem) return ServiceResult<FuelExpenseView>.BadRequest(problem);
        if (DhakaTime.ParseToUtc(r.PurchasedAt) is not { } purchasedAt) return ServiceResult<FuelExpenseView>.BadRequest("Enter the purchase date and time.");
        if (purchasedAt > now.AddMinutes(10)) return ServiceResult<FuelExpenseView>.BadRequest("The purchase time cannot be in the future.");
        if (FinanceRules.Day(DhakaDay(purchasedAt), Today(now)) is { } dayProblem) return ServiceResult<FuelExpenseView>.BadRequest(dayProblem);

        FuelExpense? record = null;
        if (id is not null)
        {
            record = await db.FuelExpenses.FirstOrDefaultAsync(x => x.Id == id && x.TransportOwnerId == ownerId);
            if (record is null) return ServiceResult<FuelExpenseView>.NotFound(RecordNotFound);
        }
        var (bus, busProblem, status) = await CheckBusAndTripAsync(ownerId, r.BusId, r.TripId, record?.TripId);
        if (bus is null) return new ServiceResult<FuelExpenseView>(status, busProblem!);

        var total = FinanceRules.FuelTotal(r.Quantity, r.UnitPrice);
        var minute = new DateTime(purchasedAt.Ticks - purchasedAt.Ticks % TimeSpan.TicksPerMinute, DateTimeKind.Utc);
        if (!r.AllowDuplicate && await db.FuelExpenses.AnyAsync(x => x.TransportOwnerId == ownerId && x.Id != id && x.OwnerBusId == bus.Id
                && x.PurchasedAt >= minute && x.PurchasedAt < minute.AddMinutes(1) && x.Quantity == r.Quantity && x.TotalAmount == total))
        {
            return ServiceResult<FuelExpenseView>.Conflict("This fuel purchase is already recorded for this bus at the same time.");
        }

        DecodedImage? receipt = null;
        if (!string.IsNullOrWhiteSpace(r.Receipt))
        {
            try { receipt = ImageStorageService.Decode(r.Receipt, MaxReceiptBytes); }
            catch (ArgumentException e) { return ServiceResult<FuelExpenseView>.BadRequest(e.Message); }
        }

        record ??= new FuelExpense { TransportOwnerId = ownerId, CreatedById = userId, CreatedAt = now };
        if (record.Id == Guid.Empty) db.FuelExpenses.Add(record);
        record.OwnerBusId = bus.Id;
        record.TripId = r.TripId;
        record.FuelType = fuelType!;
        record.Unit = unit!;
        record.Quantity = r.Quantity;
        record.UnitPrice = r.UnitPrice;
        record.TotalAmount = total;
        record.PurchasedAt = purchasedAt;
        record.StationName = r.StationName!.Trim();
        record.Notes = Clean(r.Notes);
        record.UpdatedAt = now;
        var (oldKey, failed) = await SaveWithReceiptAsync(record, receipt, r.RemoveReceipt,
            (k, t) => { record.ReceiptKey = k; record.ReceiptContentType = t; }, () => record.ReceiptKey);
        if (failed is not null) return ServiceResult<FuelExpenseView>.BadRequest(failed);
        if (oldKey is not null) store.Delete(oldKey);

        var saved = await db.FuelExpenses.AsNoTracking().Include(x => x.OwnerBus).Include(x => x.Trip).FirstAsync(x => x.Id == record.Id);
        var view = FuelExpenseView.From(saved);
        return id is null ? ServiceResult<FuelExpenseView>.Created(view, "Fuel expense added.") : ServiceResult<FuelExpenseView>.Ok(view, "Fuel expense updated.");
    }

    public async Task<ServiceResult<bool>> DeleteFuelAsync(Guid userId, Guid id)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId) return ServiceResult<bool>.Forbidden();
        var record = await db.FuelExpenses.FirstOrDefaultAsync(x => x.Id == id && x.TransportOwnerId == ownerId);
        if (record is null) return ServiceResult<bool>.NotFound(RecordNotFound);
        db.FuelExpenses.Remove(record);
        await db.SaveChangesAsync();
        if (record.ReceiptKey is { } key) store.Delete(key);
        return ServiceResult<bool>.Ok(true, "Fuel expense deleted.");
    }

    // ---- Operating expenses ----

    public async Task<(List<OperatingExpenseView> Items, int Total, decimal Sum)?> ExpenseListAsync(Guid userId, FinanceListFilter f)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId) return null;
        var q = db.OperatingExpenses.AsNoTracking().Where(x => x.TransportOwnerId == ownerId);
        if (f.BusId is { } bus) q = q.Where(x => x.OwnerBusId == bus);
        if (f.TripId is { } trip) q = q.Where(x => x.TripId == trip);
        if (!string.IsNullOrEmpty(f.Kind)) q = q.Where(x => x.Category == f.Kind);
        if (f.From is { } from) q = q.Where(x => x.SpentOn >= from);
        if (f.To is { } to) q = q.Where(x => x.SpentOn <= to);
        var total = await q.CountAsync();
        var sum = total == 0 ? 0 : await q.SumAsync(x => x.Amount);
        q = f.Sort switch
        {
            "date_asc" => q.OrderBy(x => x.SpentOn).ThenBy(x => x.CreatedAt),
            "amount_desc" => q.OrderByDescending(x => x.Amount).ThenByDescending(x => x.SpentOn),
            "amount_asc" => q.OrderBy(x => x.Amount).ThenByDescending(x => x.SpentOn),
            _ => q.OrderByDescending(x => x.SpentOn).ThenByDescending(x => x.CreatedAt),
        };
        var items = await q.Include(x => x.OwnerBus).Include(x => x.Trip).ThenInclude(t => t!.Bus)
            .Skip((f.Page - 1) * f.PageSize).Take(f.PageSize).ToListAsync();
        return (items.Select(OperatingExpenseView.From).ToList(), total, sum);
    }

    public async Task<OperatingExpense?> ExpenseAsync(Guid userId, Guid id)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId) return null;
        return await db.OperatingExpenses.AsNoTracking().Include(x => x.OwnerBus).Include(x => x.Trip).ThenInclude(t => t!.Bus)
            .FirstOrDefaultAsync(x => x.Id == id && x.TransportOwnerId == ownerId);
    }

    public async Task<ServiceResult<OperatingExpenseView>> SaveExpenseAsync(Guid userId, Guid? id, OperatingExpenseRequest r, DateTime now)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId) return ServiceResult<OperatingExpenseView>.Forbidden();
        var category = r.Category?.Trim().ToUpperInvariant();
        if (category == ExpenseCategories.Fuel) return ServiceResult<OperatingExpenseView>.BadRequest("Record fuel under Fuel expenses and link it to the trip there, so it is counted once.");
        if (category is null || !ExpenseCategories.Recordable.Contains(category)) return ServiceResult<OperatingExpenseView>.BadRequest("Choose the expense category.");
        if (FinanceRules.Amount(r.Amount) is { } amountProblem) return ServiceResult<OperatingExpenseView>.BadRequest(amountProblem);
        if (!DateOnly.TryParseExact(r.SpentOn?.Trim(), "yyyy-MM-dd", out var day)) return ServiceResult<OperatingExpenseView>.BadRequest("Enter the expense date.");
        if (FinanceRules.Day(day, Today(now)) is { } dayProblem) return ServiceResult<OperatingExpenseView>.BadRequest(dayProblem);
        if (FinanceRules.Note(r.Description) is { } noteProblem) return ServiceResult<OperatingExpenseView>.BadRequest(noteProblem);
        if (category == ExpenseCategories.Other && string.IsNullOrWhiteSpace(r.Description)) return ServiceResult<OperatingExpenseView>.BadRequest("Describe what an “Other” expense was for.");

        OperatingExpense? record = null;
        if (id is not null)
        {
            record = await db.OperatingExpenses.FirstOrDefaultAsync(x => x.Id == id && x.TransportOwnerId == ownerId);
            if (record is null) return ServiceResult<OperatingExpenseView>.NotFound(RecordNotFound);
        }
        var (bus, busProblem, status) = await CheckBusAndTripAsync(ownerId, r.BusId, r.TripId, record?.TripId);
        if (bus is null) return new ServiceResult<OperatingExpenseView>(status, busProblem!);

        var description = Clean(r.Description);
        if (!r.AllowDuplicate && await db.OperatingExpenses.AnyAsync(x => x.TransportOwnerId == ownerId && x.Id != id && x.OwnerBusId == bus.Id
                && x.TripId == r.TripId && x.Category == category && x.Amount == r.Amount && x.SpentOn == day && x.Description == description))
        {
            return ServiceResult<OperatingExpenseView>.Conflict("The same expense is already recorded for this bus on this day.");
        }

        DecodedImage? receipt = null;
        if (!string.IsNullOrWhiteSpace(r.Receipt))
        {
            try { receipt = ImageStorageService.Decode(r.Receipt, MaxReceiptBytes); }
            catch (ArgumentException e) { return ServiceResult<OperatingExpenseView>.BadRequest(e.Message); }
        }

        record ??= new OperatingExpense { TransportOwnerId = ownerId, CreatedById = userId, CreatedAt = now };
        if (record.Id == Guid.Empty) db.OperatingExpenses.Add(record);
        record.OwnerBusId = bus.Id;
        record.TripId = r.TripId;
        record.Category = category;
        record.Amount = r.Amount;
        record.SpentOn = day;
        record.Description = description;
        record.UpdatedAt = now;
        var (oldKey, failed) = await SaveWithReceiptAsync(record, receipt, r.RemoveReceipt,
            (k, t) => { record.ReceiptKey = k; record.ReceiptContentType = t; }, () => record.ReceiptKey);
        if (failed is not null) return ServiceResult<OperatingExpenseView>.BadRequest(failed);
        if (oldKey is not null) store.Delete(oldKey);

        var saved = await db.OperatingExpenses.AsNoTracking().Include(x => x.OwnerBus).Include(x => x.Trip).ThenInclude(t => t!.Bus).FirstAsync(x => x.Id == record.Id);
        var view = OperatingExpenseView.From(saved);
        return id is null ? ServiceResult<OperatingExpenseView>.Created(view, "Expense added.") : ServiceResult<OperatingExpenseView>.Ok(view, "Expense updated.");
    }

    public async Task<ServiceResult<bool>> DeleteExpenseAsync(Guid userId, Guid id)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId) return ServiceResult<bool>.Forbidden();
        var record = await db.OperatingExpenses.FirstOrDefaultAsync(x => x.Id == id && x.TransportOwnerId == ownerId);
        if (record is null) return ServiceResult<bool>.NotFound(RecordNotFound);
        db.OperatingExpenses.Remove(record);
        await db.SaveChangesAsync();
        if (record.ReceiptKey is { } key) store.Delete(key);
        return ServiceResult<bool>.Ok(true, "Expense deleted.");
    }

    public async Task<StoredImage?> ReceiptAsync(Guid userId, string kind, Guid id)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId) return null;
        var (key, type) = kind == "fuel"
            ? await db.FuelExpenses.AsNoTracking().Where(x => x.Id == id && x.TransportOwnerId == ownerId).Select(x => new ValueTuple<string?, string?>(x.ReceiptKey, x.ReceiptContentType)).FirstOrDefaultAsync()
            : await db.OperatingExpenses.AsNoTracking().Where(x => x.Id == id && x.TransportOwnerId == ownerId).Select(x => new ValueTuple<string?, string?>(x.ReceiptKey, x.ReceiptContentType)).FirstOrDefaultAsync();
        return key is null ? null : store.Open(key, type ?? "image/jpeg");
    }

    // Saves the record with its receipt change. The new file is stored first and removed again if saving fails.
    // Returns the key of a receipt that was replaced or removed (deleted by the caller once all is saved).
    private async Task<(string? OldKey, string? Problem)> SaveWithReceiptAsync(object record, DecodedImage? receipt, bool remove,
        Action<string?, string?> set, Func<string?> current)
    {
        string? oldKey = null;
        string? newKey = null;
        if (receipt is not null)
        {
            oldKey = current();
            newKey = await store.SaveAsync(receipt.Bytes.AsMemory(0, receipt.Length), receipt.Extension);
            set(newKey, receipt.ContentType);
        }
        else if (remove && current() is { } existing)
        {
            oldKey = existing;
            set(null, null);
        }
        try
        {
            await db.SaveChangesAsync();
        }
        catch
        {
            if (newKey is not null) store.Delete(newKey);
            throw;
        }
        return (oldKey, null);
    }

    // ---- Manual revenue ----

    public async Task<(List<RevenueEntryView> Items, int Total, decimal Sum)?> RevenueListAsync(Guid userId, FinanceListFilter f)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId) return null;
        var q = db.RevenueEntries.AsNoTracking().Where(x => x.TransportOwnerId == ownerId);
        if (f.BusId is { } bus) q = q.Where(x => x.OwnerBusId == bus);
        if (f.TripId is { } trip) q = q.Where(x => x.TripId == trip);
        if (!string.IsNullOrEmpty(f.Kind)) q = q.Where(x => x.Source == f.Kind);
        if (f.From is { } from) q = q.Where(x => x.ReceivedOn >= from);
        if (f.To is { } to) q = q.Where(x => x.ReceivedOn <= to);
        var total = await q.CountAsync();
        var sum = total == 0 ? 0 : await q.SumAsync(x => x.Amount);
        q = f.Sort switch
        {
            "date_asc" => q.OrderBy(x => x.ReceivedOn).ThenBy(x => x.CreatedAt),
            "amount_desc" => q.OrderByDescending(x => x.Amount).ThenByDescending(x => x.ReceivedOn),
            "amount_asc" => q.OrderBy(x => x.Amount).ThenByDescending(x => x.ReceivedOn),
            _ => q.OrderByDescending(x => x.ReceivedOn).ThenByDescending(x => x.CreatedAt),
        };
        var items = await q.Include(x => x.OwnerBus).Include(x => x.Trip).ThenInclude(t => t!.Bus)
            .Skip((f.Page - 1) * f.PageSize).Take(f.PageSize).ToListAsync();
        return (items.Select(RevenueEntryView.From).ToList(), total, sum);
    }

    public async Task<ServiceResult<RevenueEntryView>> SaveRevenueAsync(Guid userId, Guid? id, RevenueEntryRequest r, DateTime now)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId) return ServiceResult<RevenueEntryView>.Forbidden();
        var source = r.Source?.Trim().ToUpperInvariant();
        if (source is null || !RevenueSources.Manual.Contains(source)) return ServiceResult<RevenueEntryView>.BadRequest("Choose where the money came from.");
        if (FinanceRules.Amount(r.Amount) is { } amountProblem) return ServiceResult<RevenueEntryView>.BadRequest(amountProblem);
        if (!DateOnly.TryParseExact(r.ReceivedOn?.Trim(), "yyyy-MM-dd", out var day)) return ServiceResult<RevenueEntryView>.BadRequest("Enter the date the money was received.");
        if (FinanceRules.Day(day, Today(now)) is { } dayProblem) return ServiceResult<RevenueEntryView>.BadRequest(dayProblem);
        if (FinanceRules.Note(r.Description) is { } noteProblem) return ServiceResult<RevenueEntryView>.BadRequest(noteProblem);

        RevenueEntry? record = null;
        if (id is not null)
        {
            record = await db.RevenueEntries.FirstOrDefaultAsync(x => x.Id == id && x.TransportOwnerId == ownerId);
            if (record is null) return ServiceResult<RevenueEntryView>.NotFound(RecordNotFound);
        }
        var (bus, busProblem, status) = await CheckBusAndTripAsync(ownerId, r.BusId, r.TripId, record?.TripId);
        if (bus is null) return new ServiceResult<RevenueEntryView>(status, busProblem!);

        var description = Clean(r.Description);
        if (!r.AllowDuplicate && await db.RevenueEntries.AnyAsync(x => x.TransportOwnerId == ownerId && x.Id != id && x.OwnerBusId == bus.Id
                && x.TripId == r.TripId && x.Source == source && x.Amount == r.Amount && x.ReceivedOn == day))
        {
            return ServiceResult<RevenueEntryView>.Conflict("The same amount is already recorded for this bus on this day.");
        }

        record ??= new RevenueEntry { TransportOwnerId = ownerId, CreatedById = userId, CreatedAt = now };
        if (record.Id == Guid.Empty) db.RevenueEntries.Add(record);
        record.OwnerBusId = bus.Id;
        record.TripId = r.TripId;
        record.Source = source;
        record.Amount = r.Amount;
        record.ReceivedOn = day;
        record.Description = description;
        record.UpdatedAt = now;
        await db.SaveChangesAsync();

        var saved = await db.RevenueEntries.AsNoTracking().Include(x => x.OwnerBus).Include(x => x.Trip).ThenInclude(t => t!.Bus).FirstAsync(x => x.Id == record.Id);
        var view = RevenueEntryView.From(saved);
        return id is null ? ServiceResult<RevenueEntryView>.Created(view, "Revenue added.") : ServiceResult<RevenueEntryView>.Ok(view, "Revenue updated.");
    }

    public async Task<ServiceResult<bool>> DeleteRevenueAsync(Guid userId, Guid id)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId) return ServiceResult<bool>.Forbidden();
        var record = await db.RevenueEntries.FirstOrDefaultAsync(x => x.Id == id && x.TransportOwnerId == ownerId);
        if (record is null) return ServiceResult<bool>.NotFound(RecordNotFound);
        db.RevenueEntries.Remove(record);
        await db.SaveChangesAsync();
        return ServiceResult<bool>.Ok(true, "Revenue deleted.");
    }

    // ---- The report ----

    // Everything the dashboard, analytics and reports show for one date range (and optionally one bus).
    public async Task<FinanceReport?> ReportAsync(Guid userId, DateOnly from, DateOnly to, Guid? busId)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId) return null;
        var data = await LoadAsync(ownerId, FinanceCalculator.HistoryStart(from, to), to, busId, from);
        return data is null ? null : FinanceCalculator.Build(from, to, data.Value.Buses, data.Value.Trips, data.Value.Entries);
    }

    // The records of the owner's buses from `start` to `end`, as plain entries. Buses: the owner's current buses, plus
    // removed buses that still have records in the period (so money spent never disappears from the totals).
    private async Task<(List<FinanceBus> Buses, List<FinanceTrip> Trips, List<FinanceEntry> Entries)?> LoadAsync(Guid ownerId, DateOnly start,
        DateOnly end, Guid? busId, DateOnly rangeFrom)
    {
        var busQuery = db.OwnerBuses.AsNoTracking().Where(b => b.TransportOwnerId == ownerId);
        if (busId is not null) busQuery = busQuery.Where(b => b.Id == busId);
        var allBuses = await busQuery.ToListAsync();
        if (busId is not null && allBuses.All(b => b.DeletedAt != null)) return null;
        var ids = allBuses.Select(b => b.Id).ToList();
        var startUtc = DayStartUtc(start);
        var endUtc = DayStartUtc(end.AddDays(1));

        var fuel = await db.FuelExpenses.AsNoTracking().Where(f => ids.Contains(f.OwnerBusId) && f.PurchasedAt >= startUtc && f.PurchasedAt < endUtc).ToListAsync();
        var expenses = await db.OperatingExpenses.AsNoTracking().Where(e => ids.Contains(e.OwnerBusId) && e.SpentOn >= start && e.SpentOn <= end).ToListAsync();
        var manual = await db.RevenueEntries.AsNoTracking().Where(r => ids.Contains(r.OwnerBusId) && r.ReceivedOn >= start && r.ReceivedOn <= end).ToListAsync();

        var entries = new List<FinanceEntry>();
        entries.AddRange(fuel.Select(f => new FinanceEntry(FinanceKinds.Expense, ExpenseCategories.Fuel, f.OwnerBusId, f.TripId, DhakaDay(f.PurchasedAt),
            f.TotalAmount, f.Id, f.Quantity, f.Unit)));
        entries.AddRange(expenses.Select(e => new FinanceEntry(FinanceKinds.Expense, e.Category, e.OwnerBusId, e.TripId, e.SpentOn, e.Amount, e.Id)));
        entries.AddRange(manual.Select(r => new FinanceEntry(FinanceKinds.Revenue, r.Source, r.OwnerBusId, r.TripId, r.ReceivedOn, r.Amount, r.Id)));

        // Trips: those the linked drivers drove in the period, and any trip a record points at.
        var tripBus = new Dictionary<Guid, Guid>();
        foreach (var e in entries.Where(e => e.TripId is not null)) tripBus.TryAdd(e.TripId!.Value, e.BusId);
        var links = allBuses.Where(b => b.DeletedAt == null && b.AssignedDriverId != null && b.DriverLinkStatus == OwnerBusDriverLinkStatus.Accepted && b.DriverLinkAcceptedAt != null)
            .Select(b => (Bus: b.Id, Driver: b.AssignedDriverId!.Value, Since: b.DriverLinkAcceptedAt!.Value)).ToList();
        var drivers = links.Select(l => l.Driver).ToList();
        var referenced = tripBus.Keys.ToList();
        var trips = await db.DriverTrips.AsNoTracking().Include(t => t.Bus)
            .Where(t => referenced.Contains(t.Id) || (drivers.Contains(t.DriverId) && t.ScheduleDate >= start && t.ScheduleDate <= end))
            .ToListAsync();
        var financeTrips = new List<FinanceTrip>();
        foreach (var t in trips)
        {
            if (!tripBus.TryGetValue(t.Id, out var owner))
            {
                var link = links.FirstOrDefault(l => l.Driver == t.DriverId && t.ScheduleDate >= DhakaDay(l.Since));
                if (link.Driver == Guid.Empty) continue;
                owner = link.Bus;
            }
            financeTrips.Add(new FinanceTrip(t.Id, t.Code, owner, t.BusId, FinanceTripView.RouteName(t.Bus), t.ScheduleDate, t.Status));
        }

        // App revenue: paid, completed bookings the linked driver carried since the link was accepted.
        foreach (var link in links)
        {
            var since = link.Since > startUtc ? link.Since : startUtc;
            var bookings = await db.BusBookings.AsNoTracking()
                .Where(b => b.DriverId == link.Driver && b.Status == BookingStatus.Completed && b.PaymentStatus == BookingPaymentStatus.Paid
                    && b.CompletedAt != null && b.CompletedAt >= since && b.CompletedAt < endUtc)
                .Select(b => new { b.Id, b.Fare, b.BusId, b.Direction, b.BoardedAt, b.CompletedAt })
                .ToListAsync();
            var driverTrips = trips.Where(t => t.DriverId == link.Driver && t.ActualDeparture != null).ToList();
            foreach (var b in bookings)
            {
                var at = b.BoardedAt ?? b.CompletedAt!.Value;
                var trip = driverTrips.FirstOrDefault(t => t.BusId == b.BusId && t.Direction == b.Direction && t.ActualDeparture <= at
                    && (t.ActualArrival == null || at <= t.ActualArrival.Value.AddMinutes(30)));
                entries.Add(new FinanceEntry(FinanceKinds.Revenue, RevenueSources.App, link.Bus, trip?.Id, DhakaDay(b.CompletedAt!.Value), b.Fare, b.Id));
            }
        }

        var withRecords = entries.Where(e => e.Date >= rangeFrom).Select(e => e.BusId).ToHashSet();
        var buses = allBuses.Where(b => b.DeletedAt == null || withRecords.Contains(b.Id))
            .Select(b => new FinanceBus(b.Id, b.DeletedAt == null ? b.RegistrationNumber : $"{b.RegistrationNumber} (removed)")).ToList();
        var keep = buses.Select(b => b.Id).ToHashSet();
        return (buses, financeTrips.Where(t => keep.Contains(t.BusId)).ToList(), entries.Where(e => keep.Contains(e.BusId)).ToList());
    }

    // One trip's money: app bookings, manual revenue, fuel and other expenses linked to it.
    public async Task<TripBreakdownView?> TripBreakdownAsync(Guid userId, Guid tripId)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId) return null;
        var trip = await db.DriverTrips.AsNoTracking().Include(t => t.Bus).FirstOrDefaultAsync(t => t.Id == tripId);
        if (trip is null) return null;
        var data = await LoadAsync(ownerId, trip.ScheduleDate.AddDays(-1), trip.ScheduleDate.AddDays(2), null, trip.ScheduleDate.AddDays(-1));
        var ownerBus = data?.Trips.FirstOrDefault(t => t.Id == tripId)?.BusId;
        // Records linked to the trip on another day (a toll paid the day after) still belong to it.
        var linkedBus = await db.FuelExpenses.Where(f => f.TripId == tripId && f.TransportOwnerId == ownerId).Select(f => (Guid?)f.OwnerBusId)
            .Union(db.OperatingExpenses.Where(e => e.TripId == tripId && e.TransportOwnerId == ownerId).Select(e => (Guid?)e.OwnerBusId))
            .Union(db.RevenueEntries.Where(r => r.TripId == tripId && r.TransportOwnerId == ownerId).Select(r => (Guid?)r.OwnerBusId))
            .FirstOrDefaultAsync();
        var busId = ownerBus ?? linkedBus;
        if (busId is null) return null;
        var bus = await db.OwnerBuses.AsNoTracking().FirstAsync(b => b.Id == busId);

        var app = data?.Entries.Where(e => e.TripId == tripId && e.Kind == FinanceKinds.Revenue && e.Category == RevenueSources.App).ToList() ?? [];
        var revenue = await db.RevenueEntries.AsNoTracking().Include(x => x.OwnerBus).Include(x => x.Trip).ThenInclude(t => t!.Bus)
            .Where(x => x.TripId == tripId && x.TransportOwnerId == ownerId).OrderBy(x => x.ReceivedOn).ToListAsync();
        var fuel = await db.FuelExpenses.AsNoTracking().Include(x => x.OwnerBus).Include(x => x.Trip)
            .Where(x => x.TripId == tripId && x.TransportOwnerId == ownerId).OrderBy(x => x.PurchasedAt).ToListAsync();
        var expenses = await db.OperatingExpenses.AsNoTracking().Include(x => x.OwnerBus).Include(x => x.Trip).ThenInclude(t => t!.Bus)
            .Where(x => x.TripId == tripId && x.TransportOwnerId == ownerId).OrderBy(x => x.SpentOn).ToListAsync();

        var totalRevenue = app.Sum(e => e.Amount) + revenue.Sum(r => r.Amount);
        var totalExpenses = fuel.Sum(f => f.TotalAmount) + expenses.Sum(e => e.Amount);
        return new TripBreakdownView(FinanceTripView.From(trip), bus.Id, bus.RegistrationNumber, new AppRevenueView(app.Count, app.Sum(e => e.Amount)),
            revenue.Select(RevenueEntryView.From).ToList(), fuel.Select(FuelExpenseView.From).ToList(), expenses.Select(OperatingExpenseView.From).ToList(),
            totalRevenue, totalExpenses, totalRevenue - totalExpenses, FinanceCalculator.Margin(totalRevenue, totalRevenue - totalExpenses));
    }

    private static string? Clean(string? text) => string.IsNullOrWhiteSpace(text) ? null : text.Trim();
}
