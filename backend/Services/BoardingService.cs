using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using SmartCommute.Server.Data;
using SmartCommute.Server.Models;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Services;

// F20: boarding sessions and reports for one commuter. The commuter is always the user in the token, so nobody can
// start, end or report another person's wait. Statistics are never written here: reports are saved, and the
// statistics job turns them into aggregates (so a request can never change aggregates directly).
public class BoardingService(AppDbContext db, BusRouteCache routes, NotificationService notifications, IOptions<BoardingOptions> options)
{
    // A live bus further past the stop than this (along the route) has passed it.
    private const double PassedKm = 0.15;

    // Used for an arrival time when the bus is not moving fast enough to judge its speed.
    private const double TypicalBusSpeedKmh = 18;
    private BoardingOptions Options => options.Value;

    public BoardingSessionView View(BoardingSession s, BusViewModel? route, DateTime now) => BoardingSessionView.From(s, route, now, Options.ReportGraceMinutes);

    public static string? NormalizeDirection(string? value) => string.IsNullOrWhiteSpace(value)
        ? TravelDirections.Forward
        : value.Trim().ToUpperInvariant() switch
        {
            "FORWARD" => TravelDirections.Forward,
            "RETURN" => TravelDirections.Return,
            _ => null,
        };

    public static string? NormalizeOutcome(string? value) =>
        (value ?? "").Trim().Replace("'", "").Replace("’", "").Replace("_", "").Replace(" ", "").ToUpperInvariant() switch
        {
            "BOARDED" => BoardingOutcome.Boarded,
            "COULDNOTBOARD" or "COULDNTBOARD" or "NOTBOARDED" => BoardingOutcome.CouldNotBoard,
            _ => null,
        };

    public static string? NormalizeReason(string? value) =>
        (value ?? "").Trim().Replace("_", "").Replace(" ", "").Replace("'", "").ToUpperInvariant() switch
        {
            "CROWDED" or "TOOCROWDED" => BoardingFailureReason.Crowded,
            "DIDNOTSTOP" or "DIDNTSTOP" or "BUSDIDNTSTOP" or "BUSDIDNOTSTOP" => BoardingFailureReason.DidNotStop,
            "OTHER" => BoardingFailureReason.Other,
            _ => null,
        };

    public static string? NormalizeCrowd(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : CrowdLevels.All.FirstOrDefault(c => c == value.Trim().ToUpperInvariant());

    // ---- Sessions ----

    public async Task<ServiceResult<BoardingSession>> StartAsync(Guid userId, StartBoardingSessionRequest request, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var direction = NormalizeDirection(request.Direction);
        if (direction is null)
        {
            return ServiceResult<BoardingSession>.BadRequest("Direction must be FORWARD or RETURN.");
        }
        var route = await routes.ByIdAsync(request.BusId!.Value);
        if (route is null)
        {
            return ServiceResult<BoardingSession>.NotFound("That bus was not found.");
        }
        // The stop must be one of this bus's own stops, never a stop of another route with the same name.
        var stopId = request.StopId!.Value.ToString();
        var ordered = route.Stops.OrderBy(s => s.Order).ToList();
        var index = ordered.FindIndex(s => s.Id == stopId);
        if (index < 0)
        {
            return ServiceResult<BoardingSession>.BadRequest($"{route.BusName} does not stop there. Choose one of its stops.");
        }
        if (direction == TravelDirections.Return && !route.RunsBothWays)
        {
            return ServiceResult<BoardingSession>.BadRequest($"{route.BusName} only runs one way.");
        }
        // At the end of the line nobody boards in that direction.
        if ((direction == TravelDirections.Forward && index == ordered.Count - 1) || (direction == TravelDirections.Return && index == 0))
        {
            return ServiceResult<BoardingSession>.BadRequest($"{ordered[index].Name} is the last stop in that direction. Choose the other direction.");
        }

        var existing = await db.BoardingSessions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == userId && s.Status == BoardingSessionStatus.Waiting);
        if (existing is not null)
        {
            if (existing.ExpiresAt > now)
            {
                return ServiceResult<BoardingSession>.Conflict("You are already waiting for a bus. Report what happened or cancel that wait first.");
            }
            // An old wait nobody reported: close it now rather than blocking the new one.
            await ExpireAsync(existing.Id, now);
        }

        var hourAgo = now.AddHours(-1);
        if (await db.BoardingSessions.CountAsync(s => s.UserId == userId && s.CreatedAt >= hourAgo) >= Options.MaxSessionsPerHour)
        {
            return new ServiceResult<BoardingSession>(StatusCodes.Status429TooManyRequests, "You have started many waits in the last hour. Please try again later.");
        }

        var session = new BoardingSession
        {
            UserId = userId,
            BusId = request.BusId.Value,
            BusStopId = request.StopId.Value,
            Direction = direction,
            Status = BoardingSessionStatus.Waiting,
            NotifyOnApproach = request.NotifyOnApproach ?? true,
            StartedAt = now,
            ExpiresAt = now.AddMinutes(Math.Max(5, Options.SessionMinutes)),
            CreatedAt = now,
            UpdatedAt = now,
        };
        db.BoardingSessions.Add(session);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException e) when (e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Two starts at the same moment: the partial unique index let only one through.
            return ServiceResult<BoardingSession>.Conflict("You are already waiting for a bus. Report what happened or cancel that wait first.");
        }
        return ServiceResult<BoardingSession>.Created(session, "Boarding session started successfully.");
    }

    public async Task<BoardingSession?> CurrentAsync(Guid userId, DateTime now)
    {
        var session = await db.BoardingSessions.AsNoTracking()
            .FirstOrDefaultAsync(s => s.UserId == userId && s.Status == BoardingSessionStatus.Waiting);
        // Past expiry plus the grace period it can no longer be reported; the job will close it.
        return session is not null && now <= session.ExpiresAt.AddMinutes(Options.ReportGraceMinutes) ? session : null;
    }

    public async Task<ServiceResult<BoardingSession>> GetAsync(Guid userId, Guid sessionId)
    {
        var session = await db.BoardingSessions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId);
        // Another user's session is reported as not found, so its existence is not revealed.
        return session is null ? ServiceResult<BoardingSession>.NotFound("Boarding session not found.") : ServiceResult<BoardingSession>.Ok(session);
    }

    public async Task<List<(BoardingSession Session, BoardingReport? Report)>> MineAsync(Guid userId, int limit)
    {
        var rows = await db.BoardingSessions.AsNoTracking().Include(s => s.Report)
            .Where(s => s.UserId == userId)
            .OrderByDescending(s => s.CreatedAt).Take(Math.Clamp(limit, 1, 100))
            .ToListAsync();
        return rows.Select(s => (s, s.Report)).ToList();
    }

    public async Task<ServiceResult<BoardingSession>> CancelAsync(Guid userId, Guid sessionId, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var session = await db.BoardingSessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId);
        if (session is null)
        {
            return ServiceResult<BoardingSession>.NotFound("Boarding session not found.");
        }
        if (session.Status != BoardingSessionStatus.Waiting)
        {
            return ServiceResult<BoardingSession>.Conflict("This wait has already ended.");
        }
        session.Status = BoardingSessionStatus.Cancelled;
        session.CompletedAt = now;
        session.UpdatedAt = now;
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult<BoardingSession>.Conflict("This wait has already ended.");
        }
        return ServiceResult<BoardingSession>.Ok(session, "Wait cancelled.");
    }

    // Turns the "your bus is almost here" alert on or off for one of the caller's open waits.
    public async Task<ServiceResult<BoardingSession>> SetNotifyAsync(Guid userId, Guid sessionId, bool notify, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var session = await db.BoardingSessions.FirstOrDefaultAsync(s => s.Id == sessionId && s.UserId == userId);
        if (session is null)
        {
            return ServiceResult<BoardingSession>.NotFound("Boarding session not found.");
        }
        if (session.Status != BoardingSessionStatus.Waiting)
        {
            return ServiceResult<BoardingSession>.Conflict("This wait has already ended.");
        }
        session.NotifyOnApproach = notify;
        session.UpdatedAt = now;
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            return ServiceResult<BoardingSession>.Conflict("This wait has just changed. Please try again.");
        }
        return ServiceResult<BoardingSession>.Ok(session, notify ? "We'll tell you when your bus is close." : "Bus alerts are off for this wait.");
    }

    // ---- "Your bus is almost here" ----

    // Whether a bus this far (km along the route, negative once past) and this many minutes away is close enough to
    // alert. Null distance means the bus could not be placed on the route: no alert, since closeness is unknown.
    public static bool IsApproaching(double? kmToStop, int? etaMinutes, BoardingOptions o)
    {
        if (kmToStop is not { } km || km < -PassedKm)
        {
            return false;
        }
        return km * 1000 <= o.ApproachMeters || etaMinutes is { } eta && eta <= o.ApproachMinutes;
    }

    // Called when a driver's phone sends a new position: every commuter waiting for that route, in that direction,
    // with alerts on and not yet alerted, is told once when the bus is close to their stop. Only real GPS from a trip
    // in progress counts; without it nobody is told a bus is near. Returns how many commuters were alerted.
    public async Task<int> NotifyApproachingForDriverAsync(Guid driverId, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var fix = await db.LiveLocations.AsNoTracking()
            .Where(l => l.DriverId == driverId && l.IsSharing && l.Latitude != null && l.Longitude != null && l.Trip!.Status == DriverTripStatus.InProgress)
            .OrderByDescending(l => l.LastUpdatedAt)
            .Select(l => new { l.BusId, l.Trip!.Direction, Lat = l.Latitude!.Value, Lng = l.Longitude!.Value, l.Speed })
            .FirstOrDefaultAsync();
        if (fix is null)
        {
            return 0;
        }
        var waiting = await db.BoardingSessions.AsNoTracking()
            .Where(s => s.BusId == fix.BusId && s.Direction == fix.Direction && s.Status == BoardingSessionStatus.Waiting
                && s.NotifyOnApproach && s.ApproachNotifiedAt == null && s.ExpiresAt > now)
            .Select(s => new { s.Id, s.UserId, s.BusStopId })
            .ToListAsync();
        if (waiting.Count == 0)
        {
            return 0;
        }
        var route = await routes.ByIdAsync(fix.BusId);
        if (route is null)
        {
            return 0;
        }
        var stops = BookingRouteMatcher.Ordered(route);
        var label = route.RouteNumber is { Length: > 0 } number ? $"{route.BusName} ({number})" : route.BusName;
        var alerted = 0;
        foreach (var w in waiting)
        {
            var index = stops.FindIndex(s => s.Id == w.BusStopId.ToString());
            if (index < 0)
            {
                continue;
            }
            var km = BookingRouteMatcher.KmToPickup(stops, fix.Direction, index, fix.Lat, fix.Lng);
            var distance = km is { } k ? Math.Max(0, k) : (double?)null;
            var eta = BookingRouteMatcher.EtaMinutes(distance, fix.Speed, TypicalBusSpeedKmh);
            if (!IsApproaching(km, eta, Options))
            {
                continue;
            }
            // Claimed in one statement, so two position updates arriving together cannot both alert.
            var claimed = await db.BoardingSessions
                .Where(s => s.Id == w.Id && s.ApproachNotifiedAt == null && s.Status == BoardingSessionStatus.Waiting && s.NotifyOnApproach)
                .ExecuteUpdateAsync(x => x.SetProperty(s => s.ApproachNotifiedAt, now));
            if (claimed == 0)
            {
                continue;
            }
            var meters = Math.Max(50, (int)Math.Round(distance!.Value * 1000 / 50) * 50);
            notifications.Notify(w.UserId, "Your bus is almost here",
                $"A {label} bus is about {meters} m from {stops[index].Name}" + (eta is { } m ? $" (about {Math.Max(1, m)} min)." : ".")
                + " Get ready, then tell us whether you got on.",
                NotificationTypes.Info, "/boarding-assistant", NotificationCategories.Boarding, relatedId: w.Id);
            alerted++;
        }
        if (alerted > 0)
        {
            await db.SaveChangesAsync();
        }
        return alerted;
    }

    private Task<int> ExpireAsync(Guid sessionId, DateTime now) => db.BoardingSessions
        .Where(s => s.Id == sessionId && s.Status == BoardingSessionStatus.Waiting)
        .ExecuteUpdateAsync(x => x.SetProperty(s => s.Status, BoardingSessionStatus.Expired)
            .SetProperty(s => s.CompletedAt, now).SetProperty(s => s.UpdatedAt, now));

    // Closes every wait past its expiry and grace period. Called by the statistics job.
    public Task<int> ExpireDueAsync(DateTime now)
    {
        var cutoff = now.AddMinutes(-Options.ReportGraceMinutes);
        return db.BoardingSessions
            .Where(s => s.Status == BoardingSessionStatus.Waiting && s.ExpiresAt < cutoff)
            .ExecuteUpdateAsync(x => x.SetProperty(s => s.Status, BoardingSessionStatus.Expired)
                .SetProperty(s => s.CompletedAt, now).SetProperty(s => s.UpdatedAt, now));
    }

    // ---- Reports ----

    public async Task<ServiceResult<BoardingReport>> ReportAsync(Guid userId, SubmitBoardingReportRequest request, DateTime? nowUtc = null)
    {
        var now = nowUtc ?? DateTime.UtcNow;
        var outcome = NormalizeOutcome(request.Outcome);
        if (outcome is null)
        {
            return ServiceResult<BoardingReport>.BadRequest("Outcome must be BOARDED or COULD_NOT_BOARD.");
        }
        string? reason = null;
        if (outcome == BoardingOutcome.CouldNotBoard)
        {
            reason = NormalizeReason(request.Reason);
            if (reason is null)
            {
                return ServiceResult<BoardingReport>.BadRequest("Choose why you could not board: too crowded, the bus didn't stop, or other.");
            }
        }
        else if (!string.IsNullOrWhiteSpace(request.Reason))
        {
            return ServiceResult<BoardingReport>.BadRequest("A reason is only needed when you could not board.");
        }
        var crowd = NormalizeCrowd(request.CrowdLevel);
        if (!string.IsNullOrWhiteSpace(request.CrowdLevel) && crowd is null)
        {
            return ServiceResult<BoardingReport>.BadRequest("Crowd level must be LOW, MEDIUM or HIGH.");
        }

        var session = await db.BoardingSessions.FirstOrDefaultAsync(s => s.Id == request.SessionId && s.UserId == userId);
        if (session is null)
        {
            return ServiceResult<BoardingReport>.NotFound("Boarding session not found.");
        }
        if (session.Status is BoardingSessionStatus.Boarded or BoardingSessionStatus.CouldNotBoard
            || await db.BoardingReports.AnyAsync(r => r.SessionId == session.Id))
        {
            return ServiceResult<BoardingReport>.Conflict("You have already reported this wait.");
        }
        if (session.Status != BoardingSessionStatus.Waiting)
        {
            return ServiceResult<BoardingReport>.Conflict(session.Status == BoardingSessionStatus.Cancelled
                ? "This wait was cancelled, so it cannot be reported."
                : "This wait has expired, so it cannot be reported any more.");
        }
        if (now > session.ExpiresAt.AddMinutes(Options.ReportGraceMinutes))
        {
            return ServiceResult<BoardingReport>.Conflict("This wait has expired, so it cannot be reported any more.");
        }
        if (now < session.StartedAt)
        {
            return ServiceResult<BoardingReport>.BadRequest("The report time is before the wait started.");
        }

        var suspicious = await SuspicionAsync(userId, session, now);
        var report = new BoardingReport
        {
            UserId = userId,
            SessionId = session.Id,
            BusId = session.BusId,
            BusStopId = session.BusStopId,
            Direction = session.Direction,
            Outcome = outcome,
            Reason = reason,
            CrowdLevel = crowd,
            ReportedAt = now,
            LocalHour = BoardingPredictor.LocalHour(now),
            DayType = BoardingPredictor.DayTypeOf(now, Options),
            IsSuspicious = suspicious is not null,
            SuspiciousReason = suspicious,
            CreatedAt = now,
        };
        db.BoardingReports.Add(report);
        session.Status = outcome == BoardingOutcome.Boarded ? BoardingSessionStatus.Boarded : BoardingSessionStatus.CouldNotBoard;
        session.CompletedAt = now;
        session.UpdatedAt = now;
        try
        {
            await db.SaveChangesAsync();
        }
        catch (Exception e) when (e is DbUpdateConcurrencyException
            || (e is DbUpdateException && e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }))
        {
            // A second tap, or the expiry job, got there first.
            return ServiceResult<BoardingReport>.Conflict("You have already reported this wait.");
        }
        var message = outcome == BoardingOutcome.Boarded
            ? "Thanks! Your report helps other commuters."
            : "Thanks for reporting. Here are other ways to get on a bus.";
        return ServiceResult<BoardingReport>.Created(report, message);
    }

    // Why a report should not count towards statistics, or null when it looks genuine. The report is still saved,
    // and the commuter is not told: the flow stays simple for genuine passengers.
    private async Task<string?> SuspicionAsync(Guid userId, BoardingSession session, DateTime now)
    {
        if ((now - session.StartedAt).TotalSeconds < Options.MinSecondsBeforeReport)
        {
            return "reported-too-fast";
        }
        var dayAgo = now.AddDays(-1);
        if (await db.BoardingReports.CountAsync(r => r.UserId == userId && r.CreatedAt >= dayAgo && !r.IsDemo) >= Options.MaxCountedReportsPerDay)
        {
            return "too-many-reports-today";
        }
        var recent = now.AddMinutes(-Options.RepeatReportMinutes);
        if (await db.BoardingReports.AnyAsync(r => r.UserId == userId && r.BusId == session.BusId && r.BusStopId == session.BusStopId
                && r.CreatedAt >= recent && !r.IsSuspicious))
        {
            return "repeat-report";
        }
        return null;
    }
}
