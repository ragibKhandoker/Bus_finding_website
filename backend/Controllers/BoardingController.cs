using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using SmartCommute.Server.Services;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Controllers;

// F20: Missed Boarding Assistant. Every endpoint needs a sign-in. The commuter is always the user in the token, so
// sessions and reports are only ever the caller's own; predictions and insights are aggregates that never name a
// passenger. Writes are rate-limited ("boarding" policy) on top of the per-user limits in BoardingService.
[Authorize]
[Route("api/boarding")]
public class BoardingController(BoardingService boarding, BoardingInsightsService insights, BusRouteCache routes) : ApiControllerBase
{
    private static DateTime Now => DateTime.UtcNow;

    private async Task<BoardingSessionView> ViewAsync(Models.BoardingSession s) => boarding.View(s, await routes.ByIdAsync(s.BusId), Now);

    // ---- Sessions ----

    /// <summary>Start waiting for a bus at one of its stops.</summary>
    /// <remarks>Body: { "busId": "…", "stopId": "…", "direction": "FORWARD", "notifyOnApproach": true }. One wait at a time per user.</remarks>
    [EnableRateLimiting("boarding")]
    [HttpPost("sessions")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Start(StartBoardingSessionRequest request)
    {
        var result = await boarding.StartAsync(CurrentUserId, request);
        if (!result.Succeeded)
        {
            return Error(result.StatusCode, result.Message);
        }
        var view = await ViewAsync(result.Value!);
        return Created201(new { success = true, sessionId = view.Id, message = result.Message, data = view });
    }

    /// <summary>The caller's open wait, or null, with the next live bus's arrival when a driver shares GPS.</summary>
    /// <remarks>The page polls this while waiting; eta is null when no bus of the route heading that way is sharing its position.</remarks>
    [HttpGet("sessions/current")]
    public async Task<IActionResult> Current(CancellationToken ct)
    {
        var session = await boarding.CurrentAsync(CurrentUserId, Now);
        if (session is null)
        {
            return Ok(new { success = true, data = (object?)null, eta = (object?)null });
        }
        var eta = await insights.LiveEtaAsync(session.BusId, session.BusStopId, session.Direction, Now, ct);
        return Ok(new { success = true, data = await ViewAsync(session), eta });
    }

    /// <summary>Turn the "your bus is almost here" alert on or off for an open wait.</summary>
    /// <remarks>Body: { "notifyOnApproach": false }.</remarks>
    [EnableRateLimiting("boarding")]
    [HttpPost("sessions/{id:guid}/notify")]
    public async Task<IActionResult> SetNotify(Guid id, BoardingNotifyRequest request)
    {
        var result = await boarding.SetNotifyAsync(CurrentUserId, id, request.NotifyOnApproach!.Value);
        return result.Succeeded
            ? Ok(new { success = true, message = result.Message, data = await ViewAsync(result.Value!) })
            : Error(result.StatusCode, result.Message);
    }

    /// <summary>The caller's recent waits with what they reported.</summary>
    [HttpGet("sessions/my")]
    public async Task<IActionResult> Mine([FromQuery] int limit = 20)
    {
        var rows = await boarding.MineAsync(CurrentUserId, limit);
        var data = new List<object>();
        foreach (var (session, report) in rows)
        {
            data.Add(new { session = await ViewAsync(session), report = report is null ? null : BoardingReportView.From(report) });
        }
        return Ok(new { success = true, data });
    }

    /// <summary>One of the caller's waits. Another user's wait is reported as not found.</summary>
    [HttpGet("sessions/{id:guid}")]
    public async Task<IActionResult> Get(Guid id)
    {
        var result = await boarding.GetAsync(CurrentUserId, id);
        return result.Succeeded ? Ok(new { success = true, data = await ViewAsync(result.Value!) }) : Error(result.StatusCode, result.Message);
    }

    /// <summary>Stop waiting without reporting.</summary>
    [EnableRateLimiting("boarding")]
    [HttpPost("sessions/{id:guid}/cancel")]
    public async Task<IActionResult> Cancel(Guid id)
    {
        var result = await boarding.CancelAsync(CurrentUserId, id);
        return result.Succeeded
            ? Ok(new { success = true, message = result.Message, data = await ViewAsync(result.Value!) })
            : Error(result.StatusCode, result.Message);
    }

    // ---- Reports ----

    /// <summary>Say whether you boarded. One report per wait.</summary>
    /// <remarks>Body: { "sessionId": "…", "outcome": "COULD_NOT_BOARD", "reason": "CROWDED", "crowdLevel": "HIGH" }.
    /// Outcome BOARDED needs no reason.</remarks>
    [EnableRateLimiting("boarding")]
    [HttpPost("reports")]
    [ProducesResponseType(StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ErrorResponse), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Report(SubmitBoardingReportRequest request)
    {
        var result = await boarding.ReportAsync(CurrentUserId, request);
        return result.Succeeded
            ? Created201(new { success = true, message = result.Message, data = BoardingReportView.From(result.Value!) })
            : Error(result.StatusCode, result.Message);
    }

    // ---- Predictions and suggestions ----

    /// <summary>Estimated chance of boarding this bus at this stop now.</summary>
    /// <remarks>probability is null (mode observed_only) when there are too few reports; confidence, sampleSize and basis are always given.</remarks>
    [HttpGet("predictions")]
    [ProducesResponseType(typeof(BoardingPredictionView), StatusCodes.Status200OK)]
    public async Task<IActionResult> Prediction([FromQuery] Guid? busId, [FromQuery] Guid? stopId, CancellationToken ct)
    {
        if (busId is not { } bus || stopId is not { } stop)
        {
            return BadRequestError("busId and stopId are required.");
        }
        var route = await routes.ByIdAsync(bus, ct);
        if (route is null)
        {
            return NotFoundError("That bus was not found.");
        }
        if (route.Stops.All(s => s.Id != stop.ToString()))
        {
            return BadRequestError($"{route.BusName} does not stop there.");
        }
        return Ok(await insights.PredictAsync(bus, stop, Now, ct));
    }

    /// <summary>After missing a bus: the next likely buses and nearby stops on the same route.</summary>
    [HttpGet("suggestions")]
    [ProducesResponseType(typeof(BoardingSuggestionsView), StatusCodes.Status200OK)]
    public async Task<IActionResult> Suggestions([FromQuery] Guid? busId, [FromQuery] Guid? stopId, [FromQuery] string? direction, CancellationToken ct)
    {
        if (busId is not { } bus || stopId is not { } stop)
        {
            return BadRequestError("busId and stopId are required.");
        }
        var result = await insights.SuggestAsync(bus, stop, direction, Now, ct);
        return result.Succeeded ? Ok(result.Value) : Error(result.StatusCode, result.Message);
    }

    // ---- Insights ----

    /// <summary>When this bus is hard to board, by day type and hour.</summary>
    [HttpGet("insights/hard-times")]
    [ProducesResponseType(typeof(HardTimesView), StatusCodes.Status200OK)]
    public async Task<IActionResult> HardTimes([FromQuery] Guid? busId, [FromQuery] Guid? stopId, CancellationToken ct)
    {
        if (busId is not { } bus)
        {
            return BadRequestError("busId is required.");
        }
        var result = await insights.HardTimesAsync(bus, stopId, ct);
        return result.Succeeded ? Ok(result.Value) : Error(result.StatusCode, result.Message);
    }

    /// <summary>Stops where passengers report this bus passing without stopping.</summary>
    [HttpGet("insights/skip-patterns")]
    [ProducesResponseType(typeof(SkipPatternsView), StatusCodes.Status200OK)]
    public async Task<IActionResult> SkipPatterns([FromQuery] Guid? busId, CancellationToken ct)
    {
        if (busId is not { } bus)
        {
            return BadRequestError("busId is required.");
        }
        var result = await insights.SkipPatternsAsync(bus, ct);
        return result.Succeeded ? Ok(result.Value) : Error(result.StatusCode, result.Message);
    }
}
