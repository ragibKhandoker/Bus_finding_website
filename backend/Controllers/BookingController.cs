using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;
using SmartCommute.Server.Extensions;
using SmartCommute.Server.Models;
using SmartCommute.Server.Services;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Controllers;

// On-demand bus pickup bookings for passengers. The rules live in BusBookingService; a passenger only ever sees
// their own bookings (the passenger is always the signed-in user, never a value from the request).
[Authorize]
[Route("api/bookings")]
public class BookingController(BusBookingService bookings, StopService stops, IOptions<BookingOptions> options) : ApiControllerBase
{
    private IActionResult From<T>(ServiceResult<T> result, Func<T, object> body) => result.Succeeded
        ? StatusCode(result.StatusCode, body(result.Value!))
        : Error(result.StatusCode, result.Message);

    // The checkpoint nearest a GPS position, and whether the passenger is close enough to it to be picked up there.
    // A roadside spot is never a pickup point by itself: the passenger is sent to the nearest checkpoint.
    [HttpGet("nearest-checkpoint")]
    public async Task<IActionResult> NearestCheckpoint([FromQuery] double? lat, [FromQuery] double? lng, CancellationToken ct)
    {
        if (lat is not { } la || lng is not { } ln || !double.IsFinite(la) || !double.IsFinite(ln) || Math.Abs(la) > 90 || Math.Abs(ln) > 180)
        {
            return BadRequestError("lat and lng are required and must be valid coordinates.");
        }
        var near = await stops.NearbyAsync(la, ln, 5, 5, ct);
        if (near.Count == 0)
        {
            return NotFoundError("No bus checkpoint within 5 km of you. Choose your pickup on the list instead.");
        }
        var tolerance = options.Value.PickupToleranceMeters;
        var list = near.Select(s => new NearestCheckpointView(s.Name, s.Lat, s.Lng, Math.Round(s.DistanceKm * 1000), s.DistanceKm * 1000 <= tolerance, tolerance)).ToList();
        return Ok(new { success = true, data = list[0], others = list.Skip(1) });
    }

    [HttpGet("available-buses")]
    public async Task<IActionResult> Available([FromQuery] string? pickupName, [FromQuery] double? pickupLat, [FromQuery] double? pickupLng,
        [FromQuery] string? destinationName, [FromQuery] double? destinationLat, [FromQuery] double? destinationLng, CancellationToken ct)
    {
        var result = await bookings.AvailableAsync(new BookingPointRequest(pickupName, pickupLat, pickupLng),
            new BookingPointRequest(destinationName, destinationLat, destinationLng), ct);
        return From(result, list => new { success = true, count = list.Count, message = result.Message, data = list });
    }

    // Passengers book; driver accounts (the bus crew) cannot book a bus for themselves.
    [HttpPost("")]
    public async Task<IActionResult> Create(CreateBookingRequest request)
    {
        if (User.IsInRole(UserRoles.Driver))
        {
            return ForbiddenError("Driver accounts cannot book a bus. Sign in with a passenger account.");
        }
        var result = await bookings.CreateAsync(CurrentUserId, request);
        return From(result, view => new { success = true, message = result.Message, data = view });
    }

    [HttpGet("my-bookings")]
    public async Task<IActionResult> Mine([FromQuery] int limit = 50) =>
        Ok(new { success = true, data = await bookings.MineAsync(CurrentUserId, limit) });

    [HttpGet("active")]
    public async Task<IActionResult> Active() =>
        Ok(new { success = true, data = await bookings.ActiveForPassengerAsync(CurrentUserId) });

    [HttpGet("{bookingId}")]
    public async Task<IActionResult> Get(string bookingId)
    {
        var result = await bookings.GetForPassengerAsync(CurrentUserId, bookingId);
        return From(result, view => new { success = true, data = view });
    }

    [HttpPut("{bookingId}/cancel")]
    [HttpPost("{bookingId}/cancel")]
    public async Task<IActionResult> Cancel(string bookingId, [FromBody] BookingReasonRequest? request)
    {
        var result = await bookings.CancelByPassengerAsync(CurrentUserId, bookingId, request?.Reason);
        return From(result, view => new { success = true, message = result.Message, data = view });
    }
}

// The bus crew's side (the driver account assigned to the vehicle acts as driver/conductor). Every action checks on
// the server that the booking belongs to one of this crew member's buses; other bookings are "not found".
[Authorize(Policy = DriverPolicies.Approved)]
[Route("api/driver/bookings")]
public class DriverBookingController(BusBookingService bookings) : ApiControllerBase
{
    private IActionResult From(ServiceResult<BookingView> result) => result.Succeeded
        ? Ok(new { success = true, message = result.Message, data = result.Value })
        : Error(result.StatusCode, result.Message);

    // Requests waiting for an answer, accepted pickups and passengers on board, oldest first.
    [HttpGet("")]
    public async Task<IActionResult> Queue() => Ok(new { success = true, data = await bookings.CrewQueueAsync(CurrentUserId) });

    [HttpGet("summary")]
    public async Task<IActionResult> Summary() => Ok(new { success = true, data = await bookings.CrewSummaryAsync(CurrentUserId, DateTime.UtcNow) });

    [HttpGet("search/{bookingId}")]
    public async Task<IActionResult> Search(string bookingId) => From(await bookings.CrewSearchAsync(CurrentUserId, bookingId));

    [HttpPost("{bookingId}/accept")]
    public async Task<IActionResult> Accept(string bookingId) => From(await bookings.AcceptAsync(CurrentUserId, bookingId));

    [HttpPost("{bookingId}/reject")]
    public async Task<IActionResult> Reject(string bookingId, [FromBody] BookingReasonRequest? request) =>
        From(await bookings.RejectAsync(CurrentUserId, bookingId, request?.Reason));

    // After accepting, when the bus cannot reach the pickup (traffic, road closed…). A reason is required.
    [HttpPost("{bookingId}/cancel-pickup")]
    public async Task<IActionResult> CancelPickup(string bookingId, [FromBody] BookingReasonRequest? request) =>
        From(await bookings.CancelPickupAsync(CurrentUserId, bookingId, request?.Reason));

    [HttpPost("{bookingId}/boarding")]
    public async Task<IActionResult> Board(string bookingId) => From(await bookings.BoardAsync(CurrentUserId, bookingId));

    [HttpPost("{bookingId}/confirm-payment")]
    public async Task<IActionResult> ConfirmPayment(string bookingId) => From(await bookings.ConfirmPaymentAsync(CurrentUserId, bookingId));

    [HttpPost("{bookingId}/complete")]
    public async Task<IActionResult> Complete(string bookingId) => From(await bookings.CompleteAsync(CurrentUserId, bookingId));
}

// Bookings, payment records and the daily cash collection, for administrators only.
[Authorize(Roles = UserRoles.Admin)]
[Route("api/admin/bookings")]
public class AdminBookingController(BusBookingService bookings) : ApiControllerBase
{
    [HttpGet("")]
    public async Task<IActionResult> List([FromQuery] string? status, [FromQuery] string? q, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var (items, total) = await bookings.AdminListAsync(status, false, q, page, pageSize);
        return Ok(new { success = true, total, page, pageSize, data = items });
    }

    [HttpGet("active")]
    public async Task<IActionResult> Active([FromQuery] int page = 1, [FromQuery] int pageSize = 50)
    {
        var (items, total) = await bookings.AdminListAsync(null, true, null, page, pageSize);
        return Ok(new { success = true, total, page, pageSize, data = items });
    }

    [HttpGet("payments")]
    public async Task<IActionResult> Payments([FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        var (items, total) = await bookings.AdminPaymentsAsync(page, pageSize);
        return Ok(new { success = true, total, page, pageSize, data = items });
    }

    // ?date=2026-12-01 (a Dhaka day; today when left out).
    [HttpGet("daily-collections")]
    public async Task<IActionResult> DailyCollections([FromQuery] string? date)
    {
        DateOnly day;
        if (string.IsNullOrWhiteSpace(date))
        {
            day = DateOnly.FromDateTime(DhakaTime.FromUtc(DateTime.UtcNow));
        }
        else if (!DateOnly.TryParseExact(date, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out day))
        {
            return BadRequestError("date must look like 2026-12-01.");
        }
        return Ok(new { success = true, data = await bookings.DailyCollectionsAsync(day) });
    }
}
