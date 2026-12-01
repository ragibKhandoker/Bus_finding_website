using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SmartCommute.Server.Extensions;
using SmartCommute.Server.Models;
using SmartCommute.Server.Services;

namespace SmartCommute.Server.Controllers;

// Bus demand heatmap, checkpoint and route demand, the hourly pattern and predictions, for signed-in passengers and
// drivers. Only counts are returned: never who booked or boarded. The rules live in DemandCalculationService and
// DemandPredictionService.
[Authorize]
[Route("api/demand")]
public class DemandController(DemandCalculationService demand, DemandPredictionService predictions) : ApiControllerBase
{
    private (DemandFilter? Filter, IActionResult? Error) Filter(string? time, string? range, Guid? routeId = null)
    {
        var (filter, error) = DemandFilter.Parse(time, range, routeId, DateTime.UtcNow);
        return filter is null ? (null, BadRequestError(error!)) : (filter, null);
    }

    // Drivers see route-level insights for their own assigned routes only.
    private async Task<bool> MayReadRouteAsync(Guid routeId, CancellationToken ct) =>
        !User.IsInRole(UserRoles.Driver) || (await demand.AssignedRoutesAsync(CurrentUserId, ct)).Contains(routeId);

    // ?time=current|all|morning|midday|evening|night &range=today|7d|30d &routeId= &south=&west=&north=&east= (the visible map)
    [HttpGet("heatmap")]
    public async Task<IActionResult> Heatmap([FromQuery] string? time, [FromQuery] string? range, [FromQuery] Guid? routeId,
        [FromQuery] double? south, [FromQuery] double? west, [FromQuery] double? north, [FromQuery] double? east, CancellationToken ct)
    {
        var (filter, error) = Filter(time, range, routeId);
        if (error is not null)
        {
            return error;
        }
        double[]? bounds = null;
        if (south is not null || west is not null || north is not null || east is not null)
        {
            if (south is not { } s || west is not { } w || north is not { } n || east is not { } e || !(s < n) || !(w < e)
                || Math.Abs(s) > 90 || Math.Abs(n) > 90 || Math.Abs(w) > 180 || Math.Abs(e) > 180)
            {
                return BadRequestError("south, west, north and east must describe a valid map area.");
            }
            bounds = [s, w, n, e];
        }
        if (routeId is { } r && !await MayReadRouteAsync(r, ct))
        {
            return ForbiddenError("You can only see demand on your assigned route.");
        }
        return Ok(new { success = true, data = await demand.HeatmapAsync(filter!, bounds, ct) });
    }

    [HttpGet("checkpoints/{checkpointId}")]
    public async Task<IActionResult> Checkpoint(string checkpointId, [FromQuery] string? time, [FromQuery] string? range, CancellationToken ct)
    {
        var (filter, error) = Filter(time, range);
        if (error is not null)
        {
            return error;
        }
        var detail = await demand.CheckpointAsync(checkpointId, filter!, ct);
        return detail is null ? NotFoundError("Checkpoint not found.") : Ok(new { success = true, data = detail });
    }

    [HttpGet("routes/{routeId:guid}")]
    public async Task<IActionResult> Route(Guid routeId, [FromQuery] string? time, [FromQuery] string? range, CancellationToken ct)
    {
        var (filter, error) = Filter(time, range);
        if (error is not null)
        {
            return error;
        }
        if (!await MayReadRouteAsync(routeId, ct))
        {
            return ForbiddenError("You can only see demand on your assigned route.");
        }
        var view = await demand.RouteAsync(routeId, filter!, ct);
        return view is null ? NotFoundError("Route not found.") : Ok(new { success = true, data = view });
    }

    [HttpGet("trends")]
    public async Task<IActionResult> Trends([FromQuery] string? time, [FromQuery] string? range, [FromQuery] Guid? routeId, CancellationToken ct)
    {
        var (filter, error) = Filter(time, range, routeId);
        if (error is not null)
        {
            return error;
        }
        if (routeId is { } r && !await MayReadRouteAsync(r, ct))
        {
            return ForbiddenError("You can only see demand on your assigned route.");
        }
        return Ok(new { success = true, data = await demand.TrendAsync(filter!, ct) });
    }

    // ?routeId= or ?checkpointId= (neither: all of Dhaka).
    [HttpGet("predictions")]
    public async Task<IActionResult> Predictions([FromQuery] Guid? routeId, [FromQuery] string? checkpointId, [FromQuery] string? name, CancellationToken ct)
    {
        if (routeId is not null && !string.IsNullOrWhiteSpace(checkpointId))
        {
            return BadRequestError("Ask for a route or a checkpoint, not both.");
        }
        if (routeId is { } r && !await MayReadRouteAsync(r, ct))
        {
            return ForbiddenError("You can only see demand on your assigned route.");
        }
        var checkpoint = string.IsNullOrWhiteSpace(checkpointId) ? null : DemandCalculationService.CheckpointId(checkpointId);
        var label = string.IsNullOrWhiteSpace(name) ? null : name.Trim()[..Math.Min(100, name.Trim().Length)];
        return Ok(new { success = true, data = await predictions.PredictAsync(routeId, checkpoint, label, DateTime.UtcNow, ct) });
    }

    // Checkpoints by name, for the search box. Places that are not bus stops are found with /api/geocoding/search.
    // Open to everyone: it only lists public bus stop names (like /api/stops/search), no demand.
    [AllowAnonymous]
    [HttpGet("search")]
    public async Task<IActionResult> Search([FromQuery] string? query, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Trim().Length < 2)
        {
            return Ok(new { success = true, data = Array.Empty<object>() });
        }
        if (query.Length > 100)
        {
            return BadRequestError("The search text is too long.");
        }
        return Ok(new { success = true, data = await demand.SearchAsync(query, ct) });
    }
}

// The driver's demand insights: the checkpoints of their assigned routes near them, and their routes' analysis.
// For decision support only: nothing here assigns or changes a route.
[Authorize(Policy = DriverPolicies.Approved)]
[Route("api/driver/demand")]
public class DriverDemandController(DemandCalculationService demand) : ApiControllerBase
{
    [HttpGet("nearby")]
    public async Task<IActionResult> Nearby([FromQuery] double? lat, [FromQuery] double? lng, [FromQuery] double radiusKm = 5,
        [FromQuery] string? time = null, [FromQuery] string? range = null, CancellationToken ct = default)
    {
        if (lat is not { } la || lng is not { } ln || !double.IsFinite(la) || !double.IsFinite(ln) || Math.Abs(la) > 90 || Math.Abs(ln) > 180)
        {
            return BadRequestError("lat and lng are required and must be valid coordinates.");
        }
        var (filter, error) = DemandFilter.Parse(time, range, null, DateTime.UtcNow);
        if (filter is null)
        {
            return BadRequestError(error!);
        }
        var assigned = await demand.AssignedRoutesAsync(CurrentUserId, ct);
        var list = await demand.NearbyOnRoutesAsync(assigned, la, ln, Math.Clamp(radiusKm, 0.5, 15), filter, ct);
        return Ok(new { success = true, assignedRoutes = assigned.Count, data = list });
    }

    [HttpGet("assigned-route")]
    public async Task<IActionResult> AssignedRoute([FromQuery] string? time, [FromQuery] string? range, CancellationToken ct)
    {
        var (filter, error) = DemandFilter.Parse(time, range, null, DateTime.UtcNow);
        if (filter is null)
        {
            return BadRequestError(error!);
        }
        var views = new List<object>();
        foreach (var id in await demand.AssignedRoutesAsync(CurrentUserId, ct))
        {
            if (await demand.RouteAsync(id, filter, ct) is { } view)
            {
                views.Add(view);
            }
        }
        return Ok(new { success = true, data = views });
    }
}
