using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SmartCommute.Server.Extensions;
using SmartCommute.Server.Hubs;
using SmartCommute.Server.Models;
using SmartCommute.Server.Services;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Controllers;

// Live fleet tracking for bus owners. Approved bus owners only (401 signed out, 403 any other account, including drivers
// and commuters). Every endpoint answers for the signed-in owner's own organisation; another company's bus or alert
// answers 404. Real-time updates come over the SignalR hub at /hubs/fleet (see FleetHub); these endpoints give the
// first load and are what the dashboard falls back to while the hub is reconnecting.
//
// Drivers share their position with the existing endpoints (POST /api/live-location/start, /update, /stop); this
// controller only reads it.
[Authorize(Policy = BusOwnerPolicies.Approved)]
[Route("api/tracking")]
public class FleetTrackingController(FleetTrackingService fleet) : ApiControllerBase
{
    private static DateTime Now => DateTime.UtcNow;

    private object Settings => new
    {
        offlineSeconds = fleet.Settings.OfflineSeconds, stoppedMinutes = fleet.Settings.StoppedMinutes, delayMinutes = fleet.Settings.DelayMinutes,
        deviationMeters = fleet.Settings.DeviationMeters, hub = FleetHub.Path,
    };

    // Every bus of the owner with its live status, and the counts for the statistics cards.
    [HttpGet("owner/buses")]
    public async Task<IActionResult> Buses()
    {
        var now = Now;
        var buses = await fleet.FleetAsync(CurrentUserId, now);
        if (buses is null)
        {
            return ForbiddenError();
        }
        return Ok(new { success = true, serverTime = now, settings = Settings, stats = FleetStatsView.From(buses), data = buses });
    }

    // One bus with its route (stops in travel order) and its path on the current trip.
    [HttpGet("bus/{busId:guid}")]
    public async Task<IActionResult> Bus(Guid busId)
    {
        var now = Now;
        var bus = await fleet.BusAsync(CurrentUserId, busId, now);
        return bus is null ? NotFoundError(FleetTrackingService.BusNotFound) : Ok(new { success = true, serverTime = now, settings = Settings, data = bus });
    }

    // The bus's path: ?tripId= one trip (default: its latest), or ?from=&to= (UTC, at most 24 hours).
    [HttpGet("bus/{busId:guid}/history")]
    public async Task<IActionResult> History(Guid busId, [FromQuery] Guid? tripId, [FromQuery] DateTime? from, [FromQuery] DateTime? to)
    {
        var result = await fleet.HistoryAsync(CurrentUserId, busId, tripId, from?.ToUniversalTime(), to?.ToUniversalTime(), Now);
        return result.Succeeded
            ? Ok(new { success = true, count = result.Value!.Count, data = result.Value })
            : Error(result.StatusCode, result.Message);
    }

    // ?state=open|resolved|all · type=ROUTE_DEVIATION|GPS_OFFLINE|DELAYED · busId · page · pageSize
    [HttpGet("alerts")]
    public async Task<IActionResult> Alerts([FromQuery] string? state, [FromQuery] string? type, [FromQuery] Guid? busId, [FromQuery] int page = 1, [FromQuery] int pageSize = 20)
    {
        type = string.IsNullOrWhiteSpace(type) || type.Equals("all", StringComparison.OrdinalIgnoreCase) ? null : type.Trim().ToUpperInvariant();
        if (type is not null && !FleetAlertTypes.All.Contains(type))
        {
            return BadRequestError("Unknown alert type.");
        }
        page = Math.Clamp(page, 1, 10_000);
        pageSize = Math.Clamp(pageSize, 1, 50);
        var result = await fleet.AlertsAsync(CurrentUserId, new FleetAlertFilter(state?.Trim().ToLowerInvariant(), type, busId, page, pageSize));
        if (result is not { } r)
        {
            return ForbiddenError();
        }
        return Ok(new { success = true, page, pageSize, total = r.Total, totalPages = (int)Math.Ceiling(r.Total / (double)pageSize), open = r.Open, data = r.Items });
    }

    [HttpPatch("alerts/{alertId:guid}/resolve")]
    public async Task<IActionResult> Resolve(Guid alertId)
    {
        var result = await fleet.ResolveAsync(CurrentUserId, alertId, Now);
        return result.Succeeded ? Ok(new { success = true, message = result.Message, data = result.Value }) : Error(result.StatusCode, result.Message);
    }

    // ---- The driver of a bus ----

    // Body: { "contact": "driver@example.com" } or { "contact": "01712345678" }. The driver must accept before the owner
    // sees anything of them.
    [EnableRateLimiting("strict")]
    [HttpPut("bus/{busId:guid}/driver")]
    public async Task<IActionResult> RequestDriver(Guid busId, OwnerDriverLinkRequest request)
    {
        var result = await fleet.RequestDriverAsync(CurrentUserId, busId, request.Contact, Now);
        return result.Succeeded ? Ok(new { success = true, message = result.Message, data = result.Value }) : Error(result.StatusCode, result.Message);
    }

    [HttpDelete("bus/{busId:guid}/driver")]
    public async Task<IActionResult> RemoveDriver(Guid busId)
    {
        var result = await fleet.RemoveDriverAsync(CurrentUserId, busId, Now);
        return result.Succeeded ? Ok(new { success = true, message = result.Message, data = result.Value }) : Error(result.StatusCode, result.Message);
    }
}

// The driver's side of the bus links: requests from bus owners, and the bus they drive. Approved drivers only.
[Authorize(Policy = DriverPolicies.Approved)]
[Route("api/tracking/driver")]
public class DriverFleetLinkController(FleetTrackingService fleet) : ApiControllerBase
{
    [HttpGet("links")]
    public async Task<IActionResult> Links() => Ok(new { success = true, data = await fleet.DriverLinksAsync(CurrentUserId) });

    // Body: { "accept": true } or { "accept": false }.
    [HttpPost("links/{busId:guid}/respond")]
    public async Task<IActionResult> Respond(Guid busId, DriverLinkResponseRequest request)
    {
        var result = await fleet.RespondAsync(CurrentUserId, busId, request.Accept, DateTime.UtcNow);
        return result.Succeeded ? Ok(new { success = true, message = result.Message, data = result.Value }) : Error(result.StatusCode, result.Message);
    }

    [HttpDelete("links/{busId:guid}")]
    public async Task<IActionResult> Leave(Guid busId)
    {
        var result = await fleet.LeaveAsync(CurrentUserId, busId, DateTime.UtcNow);
        return result.Succeeded ? Ok(new { success = true, message = result.Message }) : Error(result.StatusCode, result.Message);
    }
}
