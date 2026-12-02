using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using SmartCommute.Server.Data;
using SmartCommute.Server.Models;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Services;

// F20: everything the Missed Boarding Assistant works out from reports: the aggregate statistics (rebuilt by the
// background job, never from a request), predictions, next-bus and alternative-stop suggestions, hard-to-board times
// and "bus did not stop" patterns. Requests read the small aggregate table (cached briefly), never every report.
// Nothing here invents a number: a probability needs enough weighted reports, an arrival time needs a bus sharing
// live GPS, and a walking time is labelled as a straight-line estimate.
public class BoardingInsightsService(AppDbContext db, BusRouteCache routes, LiveLocationService live, IMemoryCache cache,
    IOptions<BoardingOptions> options, IOptions<LiveLocationOptions> liveOptions)
{
    private BoardingOptions Options => options.Value;

    // Cached statistics are keyed by a generation number that each rebuild moves on, so new figures are served as
    // soon as they exist instead of when the old cache entry times out.
    private const string GenerationKey = "boarding:stats:generation";

    private long Generation => cache.TryGetValue(GenerationKey, out long g) ? g : 0;

    // A live bus this close to (or past) the stop is the one just missed, not the next one.
    private const double JustPassedKm = 0.15;

    // Used for an arrival time when the bus is not moving fast enough to judge its speed.
    private const double TypicalBusSpeedKmh = 18;

    // ---- Statistics job ----

    // Rebuilds stop_boarding_stats from the reports of the last MaxAgeDays, with weights as of nowUtc. Suspicious
    // reports are left out, and demo reports unless IncludeDemoData is on. Returns the number of buckets written.
    public async Task<int> RebuildStatsAsync(DateTime nowUtc, CancellationToken ct = default)
    {
        var since = nowUtc.AddDays(-Math.Max(1, Options.MaxAgeDays));
        var includeDemo = Options.IncludeDemoData;
        var reports = await db.BoardingReports.AsNoTracking()
            .Where(r => r.ReportedAt >= since && r.ReportedAt <= nowUtc && !r.IsSuspicious && (includeDemo || !r.IsDemo))
            .Select(r => new { r.BusId, r.BusStopId, r.LocalHour, r.DayType, r.ReportedAt, r.Outcome, r.Reason })
            .ToListAsync(ct);

        var buckets = reports
            .GroupBy(r => (r.BusId, r.BusStopId, r.LocalHour, r.DayType))
            .Select(g =>
            {
                var tally = BoardingPredictor.Tally(g.Select(r => (r.ReportedAt, r.Outcome == BoardingOutcome.Boarded)), nowUtc, Options);
                return new StopBoardingStats
                {
                    BusId = g.Key.BusId,
                    BusStopId = g.Key.BusStopId,
                    Hour = g.Key.LocalHour,
                    DayType = g.Key.DayType,
                    TotalReports = tally.Total,
                    SuccessfulBoardings = tally.Successful,
                    FailedBoardings = tally.Failed,
                    DidNotStopReports = g.Count(r => r.Reason == BoardingFailureReason.DidNotStop),
                    CrowdedReports = g.Count(r => r.Reason == BoardingFailureReason.Crowded),
                    WeightedSuccesses = Math.Round(tally.WeightedSuccesses, 6),
                    EffectiveSampleSize = Math.Round(tally.WeightedTotal, 6),
                    WeightedSuccessRate = BoardingPredictor.Smoothed(tally.WeightedSuccesses, tally.WeightedTotal, Options),
                    LastReportAt = tally.LastReportAt,
                    LastUpdated = nowUtc,
                };
            })
            .Where(s => s.TotalReports > 0)
            .ToList();

        if (includeDemo)
        {
            // Demo figures stay in this server's memory: the shared table is never touched (see IncludeDemoData).
            cache.Set(DemoStatsKey, buckets.Select(s => new StatRow(s.BusId, s.BusStopId, s.Hour, s.DayType, s.TotalReports, s.SuccessfulBoardings,
                s.DidNotStopReports, s.WeightedSuccesses, s.EffectiveSampleSize, s.LastReportAt, s.LastUpdated)).ToList());
            cache.Set(GenerationKey, Generation + 1);
            return buckets.Count;
        }

        // Swap the whole table in one transaction, so readers see either the old or the new figures, never half.
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync(ct);
            await db.StopBoardingStats.ExecuteDeleteAsync(ct);
            db.StopBoardingStats.AddRange(buckets);
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
        });
        db.ChangeTracker.Clear();
        cache.Set(GenerationKey, Generation + 1);
        return buckets.Count;
    }

    // ---- Reading statistics ----

    private record StatRow(Guid BusId, Guid BusStopId, int Hour, string DayType, int Total, int Successful, int DidNotStop,
        double WeightedSuccesses, double Effective, DateTime? LastReportAt, DateTime LastUpdated)
    {
        public BoardingTally Tally => new(Total, Successful, WeightedSuccesses, Effective, LastReportAt);
    }

    private static BoardingTally Sum(IEnumerable<StatRow> rows) => rows.Aggregate(BoardingTally.Empty, (t, r) => t + r.Tally);

    private const string DemoStatsKey = "boarding:stats:demo";

    private Task<List<StatRow>> RowsForBusAsync(Guid busId, CancellationToken ct) => Options.IncludeDemoData
        ? Task.FromResult(cache.TryGetValue(DemoStatsKey, out List<StatRow>? demo) && demo is not null ? demo.Where(r => r.BusId == busId).ToList() : [])
        : cache.GetOrCreateAsync($"boarding:stats:{Generation}:{busId}", e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromSeconds(Math.Max(5, Options.CacheSeconds));
            return db.StopBoardingStats.AsNoTracking().Where(s => s.BusId == busId)
                .Select(s => new StatRow(s.BusId, s.BusStopId, s.Hour, s.DayType, s.TotalReports, s.SuccessfulBoardings, s.DidNotStopReports,
                    s.WeightedSuccesses, s.EffectiveSampleSize, s.LastReportAt, s.LastUpdated))
                .ToListAsync(ct);
        })!;

    // The prediction for one bus at one stop at a moment (see BoardingPredictor.Choose for which reports it uses).
    public async Task<BoardingPredictionView> PredictAsync(Guid busId, Guid stopId, DateTime atUtc, CancellationToken ct = default)
    {
        var hour = BoardingPredictor.LocalHour(atUtc);
        var dayType = BoardingPredictor.DayTypeOf(atUtc, Options);
        var rows = (await RowsForBusAsync(busId, ct)).Where(r => r.BusStopId == stopId).ToList();
        var lastUpdated = rows.Count == 0 ? (DateTime?)null : rows.Max(r => r.LastUpdated);
        var (basis, e) = BoardingPredictor.Choose(rows.Select(r => (r.Hour, r.DayType, r.Tally)), hour, dayType, Options);
        string message;
        if (e.Mode == BoardingPredictionMode.Predicted)
        {
            var when = basis switch
            {
                BoardingPredictor.BasisThisHour => "at this time of day",
                BoardingPredictor.BasisNearbyHours => "around this time of day",
                _ => "at all times of day",
            };
            message = $"Based on {e.SampleSize} passenger reports {when}. This is an estimate, not a guarantee.";
        }
        else
        {
            message = e.SampleSize == 0
                ? "Not enough boarding reports yet. Your report will help improve future predictions."
                : $"Not enough data for a reliable prediction. {e.ObservedBoarded} of {e.SampleSize} recent reports boarded.";
        }
        return new BoardingPredictionView(busId.ToString(), stopId.ToString(), e.Probability, e.Confidence, e.SampleSize, e.EffectiveSampleSize,
            e.Mode, basis, hour, dayType, e.ObservedBoarded, e.ObservedFailed, e.LastReportAt, lastUpdated, message);
    }

    // ---- Live arrival ----

    // The next live bus of a route heading `direction` that has not reached the stop yet, or null. Only buses whose
    // drivers share GPS right now count; there is no schedule to guess from.
    private async Task<LiveEtaView?> NextLiveAsync(BusViewModel route, int stopIndex, string direction, DateTime now)
    {
        var routeId = route.Id;
        var stops = BookingRouteMatcher.Ordered(route);
        if (stopIndex < 0 || stopIndex >= stops.Count)
        {
            return null;
        }
        LiveEtaView? best = null;
        foreach (var bus in (await live.ActiveAsync(now)).Where(b => b.BusId.ToString() == routeId && b.Direction == direction))
        {
            if (bus.Latitude is not { } lat || bus.Longitude is not { } lng)
            {
                continue;
            }
            var freshness = RouteProgress.Freshness(bus.LastUpdatedAt, now, liveOptions.Value);
            if (freshness == "unavailable")
            {
                continue;
            }
            var km = BookingRouteMatcher.KmToPickup(stops, direction, stopIndex, lat, lng);
            if (km is not { } distance || distance <= JustPassedKm)
            {
                continue;
            }
            var minutes = BookingRouteMatcher.EtaMinutes(distance, bus.Speed, TypicalBusSpeedKmh) ?? int.MaxValue;
            if (best is null || minutes < best.Minutes)
            {
                best = new LiveEtaView(minutes, Math.Round(distance, 2), freshness, bus.LastUpdatedAt);
            }
        }
        return best;
    }

    // The arrival of the next live bus of this route at this stop, or null when no bus heading that way shares GPS.
    public async Task<LiveEtaView?> LiveEtaAsync(Guid busId, Guid stopId, string direction, DateTime nowUtc, CancellationToken ct = default)
    {
        var route = await routes.ByIdAsync(busId, ct);
        if (route is null)
        {
            return null;
        }
        var index = BookingRouteMatcher.Ordered(route).FindIndex(s => s.Id == stopId.ToString());
        return await NextLiveAsync(route, index, direction, nowUtc);
    }

    // ---- Suggestions ----

    // Ranking score: the probability, less a little for every minute of waiting or walking. Suggestions without a
    // probability rank after all those with one.
    private static double Score(BoardingPredictionView p, int minutes) => p.Probability is { } prob ? prob - 0.6 * minutes : double.MinValue + 1;

    public async Task<ServiceResult<BoardingSuggestionsView>> SuggestAsync(Guid busId, Guid stopId, string? directionText, DateTime nowUtc,
        CancellationToken ct = default)
    {
        var direction = BoardingService.NormalizeDirection(directionText);
        if (direction is null)
        {
            return ServiceResult<BoardingSuggestionsView>.BadRequest("Direction must be FORWARD or RETURN.");
        }
        var route = await routes.ByIdAsync(busId, ct);
        if (route is null)
        {
            return ServiceResult<BoardingSuggestionsView>.NotFound("That bus was not found.");
        }
        var ordered = BookingRouteMatcher.Ordered(route);
        var index = ordered.FindIndex(s => s.Id == stopId.ToString());
        if (index < 0)
        {
            return ServiceResult<BoardingSuggestionsView>.BadRequest($"{route.BusName} does not stop there.");
        }
        var here = ordered[index];
        var step = direction == TravelDirections.Forward ? 1 : -1;
        var nextIndex = index + step;
        var next = nextIndex >= 0 && nextIndex < ordered.Count ? ordered[nextIndex] : null;

        // A. Next likely buses: the next bus of this route, and other routes that stop here and also go on towards
        // this route's next stop (so they head the same way, not somewhere unrelated).
        var nextBuses = new List<NextBusSuggestionView>
        {
            new(route.Id, route.BusName, route.RouteNumber, here.Id!, here.Name, true, direction,
                await NextLiveAsync(route, index, direction, nowUtc), await PredictAsync(busId, stopId, nowUtc, ct)),
        };
        if (next is not null)
        {
            foreach (var other in await routes.AllAsync(ct))
            {
                if (other.Id == route.Id || !Guid.TryParse(other.Id, out var otherId))
                {
                    continue;
                }
                var otherStops = BookingRouteMatcher.Ordered(other);
                var from = BookingRouteMatcher.FindStop(otherStops, new BookingCheckpoint(here.Name, here.Lat, here.Lng), Options.SameStopMeters);
                var to = from < 0 ? -1 : BookingRouteMatcher.FindStop(otherStops, new BookingCheckpoint(next.Name, next.Lat, next.Lng), Options.SameStopMeters * 2);
                if (from < 0 || to < 0 || from == to)
                {
                    continue;
                }
                var otherDirection = from < to ? TravelDirections.Forward : TravelDirections.Return;
                if (otherDirection == TravelDirections.Return && !other.RunsBothWays)
                {
                    continue;
                }
                var otherStop = otherStops[from];
                if (!Guid.TryParse(otherStop.Id, out var otherStopId))
                {
                    continue;
                }
                nextBuses.Add(new NextBusSuggestionView(other.Id, other.BusName, other.RouteNumber, otherStop.Id!, otherStop.Name, false, otherDirection,
                    await NextLiveAsync(other, from, otherDirection, nowUtc), await PredictAsync(otherId, otherStopId, nowUtc, ct)));
            }
        }
        var rankedBuses = nextBuses
            .OrderByDescending(b => Score(b.Prediction, b.Eta?.Minutes ?? 10))
            .ThenBy(b => b.Eta?.Minutes ?? int.MaxValue)
            .ThenByDescending(b => b.SameRoute)
            .Take(6)
            .ToList();

        // B. Alternative stops on the same route within walking distance. A stop the bus reaches before this one
        // ("before") gives a chance to get on before it fills up; one after it may be quieter. The last stop in the
        // direction of travel is skipped (nobody boards there).
        var alternatives = new List<AlternativeStopSuggestionView>();
        for (var i = 0; i < ordered.Count; i++)
        {
            var isLast = direction == TravelDirections.Forward ? i == ordered.Count - 1 : i == 0;
            if (i == index || isLast || !Guid.TryParse(ordered[i].Id, out var altId))
            {
                continue;
            }
            var straight = GeoService.HaversineKm(here.Lat, here.Lng, ordered[i].Lat, ordered[i].Lng);
            if (straight > Options.MaxWalkKm)
            {
                continue;
            }
            var walkKm = Math.Round(straight * Math.Max(1, Options.WalkDetourFactor), 2);
            var walkMinutes = (int)Math.Ceiling(walkKm / Math.Max(1, Options.WalkSpeedKmh) * 60);
            var position = (i - index) * step < 0 ? "before" : "after";
            alternatives.Add(new AlternativeStopSuggestionView(ordered[i].Id!, ordered[i].Name, ordered[i].Lat, ordered[i].Lng, position, walkKm,
                walkMinutes, await NextLiveAsync(route, i, direction, nowUtc), await PredictAsync(busId, altId, nowUtc, ct)));
        }
        var rankedStops = alternatives
            .OrderByDescending(a => Score(a.Prediction, a.WalkingMinutes))
            .ThenBy(a => a.WalkingMinutes)
            .Take(4)
            .ToList();

        return ServiceResult<BoardingSuggestionsView>.Ok(new BoardingSuggestionsView(route.Id, here.Id!, here.Name, direction, next?.Name,
            rankedBuses, rankedStops,
            "Chances come from other passengers' reports and are estimates. Arrival times only appear when a driver shares live GPS. " +
            "Walking distance is a straight-line estimate."));
    }

    // ---- Insights ----

    public static string Difficulty(double successRate) => successRate < 0.5 ? "High" : successRate < 0.75 ? "Medium" : "Low";

    // When boarding this bus is hard, per day type, as runs of consecutive hours with the same difficulty. Only hours
    // with enough weighted reports are included.
    public async Task<ServiceResult<HardTimesView>> HardTimesAsync(Guid busId, Guid? stopId, CancellationToken ct = default)
    {
        var route = await routes.ByIdAsync(busId, ct);
        if (route is null)
        {
            return ServiceResult<HardTimesView>.NotFound("That bus was not found.");
        }
        if (stopId is { } s && route.Stops.All(x => x.Id != s.ToString()))
        {
            return ServiceResult<HardTimesView>.BadRequest($"{route.BusName} does not stop there.");
        }
        var rows = (await RowsForBusAsync(busId, ct)).Where(r => stopId is null || r.BusStopId == stopId).ToList();
        var windows = new List<HardTimeWindowView>();
        foreach (var dayType in BoardingDayType.All)
        {
            var hours = rows.Where(r => r.DayType == dayType).GroupBy(r => r.Hour)
                .Select(g => (Hour: g.Key, Tally: Sum(g)))
                .Where(h => h.Tally.WeightedTotal >= Options.MinEffectiveSample)
                .OrderBy(h => h.Hour)
                .ToList();
            for (var i = 0; i < hours.Count;)
            {
                var level = Difficulty(BoardingPredictor.Smoothed(hours[i].Tally.WeightedSuccesses, hours[i].Tally.WeightedTotal, Options));
                var j = i;
                var tally = hours[i].Tally;
                while (j + 1 < hours.Count && hours[j + 1].Hour == hours[j].Hour + 1
                       && Difficulty(BoardingPredictor.Smoothed(hours[j + 1].Tally.WeightedSuccesses, hours[j + 1].Tally.WeightedTotal, Options)) == level)
                {
                    j++;
                    tally += hours[j].Tally;
                }
                var rate = BoardingPredictor.Smoothed(tally.WeightedSuccesses, tally.WeightedTotal, Options);
                windows.Add(new HardTimeWindowView(dayType, hours[i].Hour, hours[j].Hour + 1, level, Math.Round(rate * 100, 1),
                    BoardingPredictor.ConfidenceFor(tally.WeightedTotal, Options) ?? BoardingConfidence.Low, tally.Total));
                i = j + 1;
            }
        }
        var message = windows.Count == 0
            ? "Not enough boarding reports yet to tell when this bus is hard to board."
            : "Difficulty: High below 50% boarding success, Medium below 75%, Low otherwise. Based on passenger reports.";
        return ServiceResult<HardTimesView>.Ok(new HardTimesView(route.Id, route.BusName, stopId?.ToString(), windows, message));
    }

    // Where and when passengers say this bus did not stop. Only "the bus didn't stop" reports are counted: a bus
    // that was too crowded to board is not treated as skipping the stop.
    public async Task<ServiceResult<SkipPatternsView>> SkipPatternsAsync(Guid busId, CancellationToken ct = default)
    {
        var route = await routes.ByIdAsync(busId, ct);
        if (route is null)
        {
            return ServiceResult<SkipPatternsView>.NotFound("That bus was not found.");
        }
        var rows = await RowsForBusAsync(busId, ct);
        var names = route.Stops.Where(s => s.Id is not null).ToDictionary(s => s.Id!, s => s.Name);
        var minReports = (int)Math.Ceiling(Options.MinEffectiveSample);
        var stops = rows.GroupBy(r => r.BusStopId)
            .Select(g =>
            {
                var total = g.Sum(r => r.Total);
                var skips = g.Sum(r => r.DidNotStop);
                var topHours = g.GroupBy(r => r.Hour).Select(h => (Hour: h.Key, Skips: h.Sum(r => r.DidNotStop)))
                    .Where(h => h.Skips > 0).OrderByDescending(h => h.Skips).ThenBy(h => h.Hour).Take(3).Select(h => h.Hour).ToList();
                return new SkipStopView(g.Key.ToString(), names.GetValueOrDefault(g.Key.ToString(), ""), skips, total,
                    total >= minReports ? Math.Round(skips * 100.0 / total, 1) : null, topHours);
            })
            .Where(s => s.DidNotStopReports > 0)
            .OrderByDescending(s => s.SkipRate ?? -1).ThenByDescending(s => s.DidNotStopReports)
            .ToList();
        var message = stops.Count == 0
            ? "No passenger has reported this bus passing a stop without stopping."
            : $"Counts only reports where passengers said the bus did not stop. A rate is shown once a stop has at least {minReports} reports.";
        return ServiceResult<SkipPatternsView>.Ok(new SkipPatternsView(route.Id, route.BusName, rows.Sum(r => r.DidNotStop), rows.Sum(r => r.Total), stops, message));
    }
}

// Every StatsIntervalMinutes: closes waits nobody reported, then rebuilds the boarding statistics.
public class BoardingStatsHostedService(IServiceScopeFactory scopes, IOptions<BoardingOptions> options, ILogger<BoardingStatsHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.StatsJobEnabled)
        {
            return;
        }
        using var timer = new PeriodicTimer(TimeSpan.FromMinutes(Math.Max(1, options.Value.StatsIntervalMinutes)));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var now = DateTime.UtcNow;
                await scope.ServiceProvider.GetRequiredService<BoardingService>().ExpireDueAsync(now);
                await scope.ServiceProvider.GetRequiredService<BoardingInsightsService>().RebuildStatsAsync(now, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Boarding statistics update failed; it will try again.");
            }
        }
        while (await timer.WaitForNextTickAsync(stoppingToken));
    }
}
