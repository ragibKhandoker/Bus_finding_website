using SmartCommute.Server.Models;
using SmartCommute.Server.Services;

namespace SmartCommute.Server.ViewModels;

// ---- Requests ----

// PurchasedAt: Dhaka time "yyyy-MM-ddTHH:mm". Receipt: an image as a data URL, only when adding or replacing one.
// AllowDuplicate: the owner confirmed that a record that looks like one already saved is really a second one.
public record FuelExpenseRequest(Guid BusId, Guid? TripId, string? FuelType, string? Unit, decimal Quantity, decimal UnitPrice,
    string? PurchasedAt, string? StationName, string? Notes, string? Receipt = null, bool RemoveReceipt = false, bool AllowDuplicate = false);

// SpentOn: "yyyy-MM-dd".
public record OperatingExpenseRequest(Guid BusId, Guid? TripId, string? Category, decimal Amount, string? SpentOn, string? Description,
    string? Receipt = null, bool RemoveReceipt = false, bool AllowDuplicate = false);

// ReceivedOn: "yyyy-MM-dd".
public record RevenueEntryRequest(Guid BusId, Guid? TripId, string? Source, decimal Amount, string? ReceivedOn, string? Description,
    bool AllowDuplicate = false);

// ---- Views ----

public record FinanceBusOption(Guid Id, string RegistrationNumber, string Status, bool HasDriver);

public record FinanceTripView(Guid Id, string Code, string Date, string Status, string Route, string StartStop, string EndStop, string Departure)
{
    public static FinanceTripView From(DriverTrip t) => new(t.Id, t.Code, t.ScheduleDate.ToString("yyyy-MM-dd"), t.Status,
        RouteName(t.Bus), t.StartStop, t.EndStop, DhakaTime.Clock(t.ActualDeparture ?? t.ScheduledDeparture));

    public static string RouteName(Bus? route) => route is null ? "" : string.IsNullOrWhiteSpace(route.RouteNumber) ? route.BusName : $"{route.BusName} ({route.RouteNumber})";
}

public record FuelExpenseView(Guid Id, Guid BusId, string RegistrationNumber, Guid? TripId, string? TripCode, string FuelType, string Unit,
    decimal Quantity, decimal UnitPrice, decimal TotalAmount, DateTime PurchasedAt, string Date, string StationName, string? Notes,
    bool HasReceipt, DateTime CreatedAt, DateTime UpdatedAt)
{
    public static FuelExpenseView From(FuelExpense f) => new(f.Id, f.OwnerBusId, f.OwnerBus?.RegistrationNumber ?? "", f.TripId, f.Trip?.Code,
        f.FuelType, f.Unit, f.Quantity, f.UnitPrice, f.TotalAmount, f.PurchasedAt, DateOnly.FromDateTime(DhakaTime.FromUtc(f.PurchasedAt)).ToString("yyyy-MM-dd"),
        f.StationName, f.Notes, f.ReceiptKey is not null, f.CreatedAt, f.UpdatedAt);
}

public record OperatingExpenseView(Guid Id, Guid BusId, string RegistrationNumber, Guid? TripId, string? TripCode, string? Route,
    string Category, decimal Amount, string SpentOn, string? Description, bool HasReceipt, DateTime CreatedAt, DateTime UpdatedAt)
{
    public static OperatingExpenseView From(OperatingExpense e) => new(e.Id, e.OwnerBusId, e.OwnerBus?.RegistrationNumber ?? "", e.TripId,
        e.Trip?.Code, e.Trip is null ? null : FinanceTripView.RouteName(e.Trip.Bus), e.Category, e.Amount, e.SpentOn.ToString("yyyy-MM-dd"),
        e.Description, e.ReceiptKey is not null, e.CreatedAt, e.UpdatedAt);
}

public record RevenueEntryView(Guid Id, Guid BusId, string RegistrationNumber, Guid? TripId, string? TripCode, string? Route, string Source,
    decimal Amount, string ReceivedOn, string? Description, DateTime CreatedAt, DateTime UpdatedAt)
{
    public static RevenueEntryView From(RevenueEntry r) => new(r.Id, r.OwnerBusId, r.OwnerBus?.RegistrationNumber ?? "", r.TripId,
        r.Trip?.Code, r.Trip is null ? null : FinanceTripView.RouteName(r.Trip.Bus), r.Source, r.Amount, r.ReceivedOn.ToString("yyyy-MM-dd"),
        r.Description, r.CreatedAt, r.UpdatedAt);
}

// Paid, completed app bookings of one trip (or of one bus on one day when no trip matched).
public record AppRevenueView(int Bookings, decimal Amount);

public record TripBreakdownView(FinanceTripView Trip, Guid BusId, string RegistrationNumber, AppRevenueView AppRevenue,
    List<RevenueEntryView> Revenue, List<FuelExpenseView> Fuel, List<OperatingExpenseView> Expenses, decimal TotalRevenue,
    decimal TotalExpenses, decimal Profit, decimal? MarginPercent);
