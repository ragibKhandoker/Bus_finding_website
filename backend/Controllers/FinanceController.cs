using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartCommute.Server.Extensions;
using SmartCommute.Server.Models;
using SmartCommute.Server.Services;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Controllers;

// Fuel & expense management for approved bus owners (401 signed out, 403 every other account, drivers and commuters
// included). Everything is limited to the signed-in owner's own company: another company's bus, trip or record
// answers 404. Dates are Dhaka days "yyyy-MM-dd".
[Authorize(Policy = BusOwnerPolicies.Approved)]
[Route("api/finance")]
public class FinanceController(FinanceService finance) : ApiControllerBase
{
    private const int MaxRangeDays = 3 * 366;
    private const string NotApproved = "Your organisation is not verified yet.";

    // ---- Buses and trips for the forms ----

    [HttpGet("buses")]
    public async Task<IActionResult> Buses() =>
        await finance.BusesAsync(CurrentUserId) is { } buses ? Ok(new { success = true, data = buses }) : ForbiddenError(NotApproved);

    [HttpGet("buses/{busId:guid}/trips")]
    public async Task<IActionResult> Trips(Guid busId, [FromQuery] string? from, [FromQuery] string? to)
    {
        var trips = await finance.TripsAsync(CurrentUserId, busId, Day(from), Day(to));
        return trips is null ? NotFoundError(FinanceService.BusNotFound) : Ok(new { success = true, data = trips });
    }

    // ---- Fuel ----

    // ?busId · tripId · fuelType · from · to · sort (date_desc | date_asc | amount_desc | amount_asc) · page · pageSize
    [HttpGet("fuel")]
    public async Task<IActionResult> FuelList([FromQuery] Guid? busId, [FromQuery] Guid? tripId, [FromQuery] string? fuelType,
        [FromQuery] string? from, [FromQuery] string? to, [FromQuery] string? sort, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var kind = Choice(fuelType, FuelTypes.All);
        if (kind == "?") return BadRequestError("Unknown fuel type.");
        var filter = Filter(busId, tripId, kind, from, to, sort, page, pageSize);
        var result = await finance.FuelListAsync(CurrentUserId, filter);
        return result is not { } r ? ForbiddenError(NotApproved) : Ok(Page(r.Items, r.Total, r.Sum, filter));
    }

    [HttpGet("fuel/{id:guid}")]
    public async Task<IActionResult> Fuel(Guid id) =>
        await finance.FuelAsync(CurrentUserId, id) is { } f ? Ok(new { success = true, data = FuelExpenseView.From(f) }) : NotFoundError(FinanceService.RecordNotFound);

    [HttpPost("fuel")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> AddFuel(FuelExpenseRequest request) => Result(await finance.SaveFuelAsync(CurrentUserId, null, request, DateTime.UtcNow));

    [HttpPut("fuel/{id:guid}")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> UpdateFuel(Guid id, FuelExpenseRequest request) => Result(await finance.SaveFuelAsync(CurrentUserId, id, request, DateTime.UtcNow));

    [HttpDelete("fuel/{id:guid}")]
    public async Task<IActionResult> DeleteFuel(Guid id) => Result(await finance.DeleteFuelAsync(CurrentUserId, id));

    [HttpGet("fuel/{id:guid}/receipt")]
    public async Task<IActionResult> FuelReceipt(Guid id) => Receipt(await finance.ReceiptAsync(CurrentUserId, "fuel", id));

    // ---- Operating (trip) expenses ----

    // ?busId · tripId · category · from · to · sort · page · pageSize
    [HttpGet("expenses")]
    public async Task<IActionResult> ExpenseList([FromQuery] Guid? busId, [FromQuery] Guid? tripId, [FromQuery] string? category,
        [FromQuery] string? from, [FromQuery] string? to, [FromQuery] string? sort, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var kind = Choice(category, ExpenseCategories.Recordable);
        if (kind == "?") return BadRequestError("Unknown expense category.");
        var filter = Filter(busId, tripId, kind, from, to, sort, page, pageSize);
        var result = await finance.ExpenseListAsync(CurrentUserId, filter);
        return result is not { } r ? ForbiddenError(NotApproved) : Ok(Page(r.Items, r.Total, r.Sum, filter));
    }

    [HttpGet("expenses/{id:guid}")]
    public async Task<IActionResult> Expense(Guid id) =>
        await finance.ExpenseAsync(CurrentUserId, id) is { } e ? Ok(new { success = true, data = OperatingExpenseView.From(e) }) : NotFoundError(FinanceService.RecordNotFound);

    [HttpPost("expenses")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> AddExpense(OperatingExpenseRequest request) => Result(await finance.SaveExpenseAsync(CurrentUserId, null, request, DateTime.UtcNow));

    [HttpPut("expenses/{id:guid}")]
    [RequestSizeLimit(10 * 1024 * 1024)]
    public async Task<IActionResult> UpdateExpense(Guid id, OperatingExpenseRequest request) => Result(await finance.SaveExpenseAsync(CurrentUserId, id, request, DateTime.UtcNow));

    [HttpDelete("expenses/{id:guid}")]
    public async Task<IActionResult> DeleteExpense(Guid id) => Result(await finance.DeleteExpenseAsync(CurrentUserId, id));

    [HttpGet("expenses/{id:guid}/receipt")]
    public async Task<IActionResult> ExpenseReceipt(Guid id) => Receipt(await finance.ReceiptAsync(CurrentUserId, "expense", id));

    // ---- Manual revenue ----

    [HttpGet("revenue")]
    public async Task<IActionResult> RevenueList([FromQuery] Guid? busId, [FromQuery] Guid? tripId, [FromQuery] string? source,
        [FromQuery] string? from, [FromQuery] string? to, [FromQuery] string? sort, [FromQuery] int page = 1, [FromQuery] int pageSize = 15)
    {
        var kind = Choice(source, RevenueSources.Manual);
        if (kind == "?") return BadRequestError("Unknown revenue source.");
        var filter = Filter(busId, tripId, kind, from, to, sort, page, pageSize);
        var result = await finance.RevenueListAsync(CurrentUserId, filter);
        return result is not { } r ? ForbiddenError(NotApproved) : Ok(Page(r.Items, r.Total, r.Sum, filter));
    }

    [HttpPost("revenue")]
    public async Task<IActionResult> AddRevenue(RevenueEntryRequest request) => Result(await finance.SaveRevenueAsync(CurrentUserId, null, request, DateTime.UtcNow));

    [HttpPut("revenue/{id:guid}")]
    public async Task<IActionResult> UpdateRevenue(Guid id, RevenueEntryRequest request) => Result(await finance.SaveRevenueAsync(CurrentUserId, id, request, DateTime.UtcNow));

    [HttpDelete("revenue/{id:guid}")]
    public async Task<IActionResult> DeleteRevenue(Guid id) => Result(await finance.DeleteRevenueAsync(CurrentUserId, id));

    // ---- Summary, analytics and reports ----

    // Everything for one period: totals, categories, buses, trips, routes, months, fuel, insights, unusual expenses.
    // ?from · to (default: this month so far) · busId
    [HttpGet("summary")]
    public async Task<IActionResult> Summary([FromQuery] string? from, [FromQuery] string? to, [FromQuery] Guid? busId)
    {
        if (Range(from, to) is not { } range) return BadRequestError($"Choose a valid date range of at most {MaxRangeDays} days.");
        var report = await finance.ReportAsync(CurrentUserId, range.From, range.To, busId);
        if (report is null) return busId is null ? ForbiddenError(NotApproved) : NotFoundError(FinanceService.BusNotFound);
        return Ok(new { success = true, data = report });
    }

    [HttpGet("trips/{tripId:guid}")]
    public async Task<IActionResult> TripBreakdown(Guid tripId) =>
        await finance.TripBreakdownAsync(CurrentUserId, tripId) is { } t ? Ok(new { success = true, data = t }) : NotFoundError("Trip not found.");

    // A CSV file. kind: summary | buses | trips | routes | categories | months | fuel | expenses | revenue.
    [HttpGet("export")]
    public async Task<IActionResult> Export([FromQuery] string? kind, [FromQuery] string? from, [FromQuery] string? to, [FromQuery] Guid? busId)
    {
        kind = (kind ?? "summary").Trim().ToLowerInvariant();
        if (!FinanceCsv.Kinds.Contains(kind)) return BadRequestError("Unknown report.");
        if (Range(from, to) is not { } range) return BadRequestError($"Choose a valid date range of at most {MaxRangeDays} days.");
        IEnumerable<object?[]> rows;
        if (kind is "fuel" or "expenses" or "revenue")
        {
            var filter = new FinanceListFilter(busId, null, null, range.From, range.To, "date_asc", 1, 10_000);
            if (kind == "fuel" && await finance.FuelListAsync(CurrentUserId, filter) is { } fuel) rows = FinanceCsv.Fuel(fuel.Items);
            else if (kind == "expenses" && await finance.ExpenseListAsync(CurrentUserId, filter) is { } expenses) rows = FinanceCsv.Expenses(expenses.Items);
            else if (kind == "revenue" && await finance.RevenueListAsync(CurrentUserId, filter) is { } revenue) rows = FinanceCsv.Revenue(revenue.Items);
            else return ForbiddenError(NotApproved);
        }
        else
        {
            var report = await finance.ReportAsync(CurrentUserId, range.From, range.To, busId);
            if (report is null) return busId is null ? ForbiddenError(NotApproved) : NotFoundError(FinanceService.BusNotFound);
            rows = FinanceCsv.Report(kind, report);
        }
        return File(FinanceCsv.Encode(rows), "text/csv; charset=utf-8", $"smartcommute-{kind}-{range.From:yyyyMMdd}-{range.To:yyyyMMdd}.csv");
    }

    // ---- Helpers ----

    private static DateOnly? Day(string? text) => DateOnly.TryParseExact(text?.Trim(), "yyyy-MM-dd", out var day) ? day : null;

    private static (DateOnly From, DateOnly To)? Range(string? from, string? to)
    {
        var today = FinanceService.Today(DateTime.UtcNow);
        var end = string.IsNullOrWhiteSpace(to) ? today : Day(to);
        var start = string.IsNullOrWhiteSpace(from) ? new DateOnly(today.Year, today.Month, 1) : Day(from);
        if (start is null || end is null || start > end || end.Value.DayNumber - start.Value.DayNumber >= MaxRangeDays) return null;
        return (start.Value, end.Value);
    }

    // "" for none / all, "?" for an unknown value.
    private static string Choice(string? value, string[] allowed)
    {
        var v = value?.Trim().ToUpperInvariant();
        if (string.IsNullOrEmpty(v) || v == "ALL") return "";
        return allowed.Contains(v) ? v : "?";
    }

    private static FinanceListFilter Filter(Guid? busId, Guid? tripId, string kind, string? from, string? to, string? sort, int page, int pageSize) =>
        new(busId, tripId, kind, Day(from), Day(to), sort?.Trim().ToLowerInvariant() ?? "date_desc", Math.Clamp(page, 1, 10_000), Math.Clamp(pageSize, 1, 100));

    private static object Page<T>(List<T> items, int total, decimal sum, FinanceListFilter f) => new
    {
        success = true, page = f.Page, pageSize = f.PageSize, total, totalPages = (int)Math.Ceiling(total / (double)f.PageSize), sum, data = items,
    };

    private IActionResult Result<T>(ServiceResult<T> result) => result.Succeeded
        ? StatusCode(result.StatusCode, new { success = true, message = result.Message, data = result.Value })
        : Error(result.StatusCode, result.Message);

    private IActionResult Receipt(StoredImage? stored)
    {
        if (stored is null) return NotFoundError("Receipt not found.");
        Response.Headers.CacheControl = "private, no-store";
        Response.Headers["X-Content-Type-Options"] = "nosniff";
        return File(stored.Content, stored.ContentType);
    }
}
