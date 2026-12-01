using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Options;
using SmartCommute.Server.Data;
using SmartCommute.Server.Models;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Services;

// The time and date filters of the demand heatmap, resolved to a UTC range and an optional Dhaka hour window.
//   time:  current (the last 2 hours), all (whole day), morning 6–10, midday 10–16, evening 16–20, night 20–24
//   range: today (since Dhaka midnight), 7d, 30d, all (every record, when no date is picked; ignored for "current")
public record DemandFilter(string Time, string Range, DateTime FromUtc, DateTime ToUtc, int? HourFrom, int? HourTo, Guid? RouteId)
{
    public static readonly string[] Times = ["current", "all", "morning", "midday", "evening", "night"];
    public static readonly string[] Ranges = ["today", "7d", "30d", "all"];
    // Earlier than any booking or boarding the app can hold.
    private static readonly DateTime AllTimeUtc = new(2000, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static (DemandFilter? Filter, string? Error) Parse(string? time, string? range, Guid? routeId, DateTime nowUtc)
    {
        var t = string.IsNullOrWhiteSpace(time) ? "all" : time.Trim().ToLowerInvariant();
        var r = string.IsNullOrWhiteSpace(range) ? "7d" : range.Trim().ToLowerInvariant();
        if (!Times.Contains(t))
        {
            return (null, "time must be current, all, morning, midday, evening or night.");
        }
        if (!Ranges.Contains(r))
        {
            return (null, "range must be today, 7d, 30d or all.");
        }
        if (t == "current")
        {
            return (new DemandFilter(t, r, nowUtc.AddHours(-2), nowUtc, null, null, routeId), null);
        }
        var from = r switch
        {
            "today" => DhakaTime.ToUtc(DhakaTime.FromUtc(nowUtc).Date),
            "30d" => nowUtc.AddDays(-30),
            "all" => AllTimeUtc,
            _ => nowUtc.AddDays(-7),
        };
        var (h1, h2) = t switch
        {
            "morning" => (6, 10),
            "midday" => (10, 16),
            "evening" => (16, 20),
            "night" => (20, 24),
            _ => (-1, -1),
        };
        return (new DemandFilter(t, r, from, nowUtc, h1 < 0 ? null : h1, h1 < 0 ? null : h2, routeId), null);
    }

    public DemandFilterView View() => new(Time, Range, RouteId?.ToString(), FromUtc, ToUtc, HourFrom is { } a ? $"{a:00}:00–{HourTo:00}:00" : null);

    public string Key => $"{Time}|{Range}|{RouteId}|{FromUtc:yyyyMMddHHmm}";
}

// Demand counted from real data, in the database (grouped queries; bookings are never loaded one by one):
//   * pickup bookings (bus_bookings) at their pickup checkpoint: every request, and how many succeeded or were cancelled;
//   * boardings (trips started on a real bus with Board) at the stop where the passenger got on.
// The two never overlap: a booking does not create a trip. Checkpoints are the bus stops, one per name, at the average
// position of that name's stops. A checkpoint's level compares its score with the busiest checkpoint for the same
// filters across Dhaka: very high from 75 %, high from 50 %, medium from 25 %, low below, none when nothing happened.
public class DemandCalculationService(AppDbContext db, StopService stops, BusRouteCache routes, IMemoryCache cache, IOptions<LiveLocationOptions> liveOptions)
{
    private static readonly TimeSpan CacheFor = TimeSpan.FromSeconds(60);
    private static readonly TimeSpan DhakaOffset = TimeSpan.FromHours(6); // Bangladesh has no daylight saving time.

    public static string Level(int score, int max)
    {
        if (score <= 0 || max <= 0)
        {
            return "none";
        }
        var share = (double)score / max;
        return share >= 0.75 ? "very-high" : share >= 0.5 ? "high" : share >= 0.25 ? "medium" : "low";
    }

    public static string CheckpointId(string name) => BusRouteMatcher.Normalize(name);

    private IQueryable<BusBooking> Bookings(DemandFilter f)
    {
        var q = db.BusBookings.AsNoTracking().Where(b => b.CreatedAt >= f.FromUtc && b.CreatedAt < f.ToUtc);
        if (f.HourFrom is { } h1 && f.HourTo is { } h2)
        {
            q = q.Where(b => b.CreatedAt.AddHours(6).Hour >= h1 && b.CreatedAt.AddHours(6).Hour < h2);
        }
        if (f.RouteId is { } route)
        {
            q = q.Where(b => b.BusId == route);
        }
        return q;
    }

    // Boardings on a real bus (Board in the app). Trips typed in by hand are left out: nobody checked them.
    private IQueryable<Trip> Boardings(DemandFilter f)
    {
        var q = db.Trips.AsNoTracking().Where(t => t.IndividualBusId != null && t.Source != "" && t.CreatedAt >= f.FromUtc && t.CreatedAt < f.ToUtc);
        if (f.HourFrom is { } h1 && f.HourTo is { } h2)
        {
            q = q.Where(t => t.CreatedAt.AddHours(6).Hour >= h1 && t.CreatedAt.AddHours(6).Hour < h2);
        }
        if (f.RouteId is { } route)
        {
            var id = route.ToString();
            q = q.Where(t => t.BusId == id);
        }
        return q;
    }

    private record Counts(int Requests, int Successful, int Cancelled, int Boardings);

    // Counts per checkpoint id for the filters, from both sources.
    private async Task<Dictionary<string, Counts>> CountsAsync(DemandFilter f, CancellationToken ct)
    {
        var bookings = await Bookings(f)
            .GroupBy(b => b.PickupName)
            .Select(g => new
            {
                Name = g.Key,
                Requests = g.Count(),
                Successful = g.Count(b => b.Status == BookingStatus.Accepted || b.Status == BookingStatus.Boarded || b.Status == BookingStatus.Completed),
                Cancelled = g.Count(b => b.Status == BookingStatus.Cancelled),
            })
            .ToListAsync(ct);
        var boardings = await Boardings(f).GroupBy(t => t.Source).Select(g => new { Name = g.Key, Count = g.Count() }).ToListAsync(ct);

        var result = new Dictionary<string, Counts>();
        foreach (var b in bookings)
        {
            var id = CheckpointId(b.Name);
            var c = result.GetValueOrDefault(id, new Counts(0, 0, 0, 0));
            result[id] = c with { Requests = c.Requests + b.Requests, Successful = c.Successful + b.Successful, Cancelled = c.Cancelled + b.Cancelled };
        }
        foreach (var t in boardings)
        {
            var id = CheckpointId(t.Name);
            var c = result.GetValueOrDefault(id, new Counts(0, 0, 0, 0));
            result[id] = c with { Boardings = c.Boardings + t.Count };
        }
        return result;
    }

    // Every checkpoint of Dhaka with its demand for the filters (cached briefly; the same filters are asked again as
    // the map is panned).
    public async Task<List<CheckpointDemandView>> AllCheckpointsAsync(DemandFilter f, CancellationToken ct)
    {
        return (await cache.GetOrCreateAsync($"demand:all:{f.Key}", async entry =>
        {
            entry.AbsoluteExpirationRelativeToNow = CacheFor;
            var counts = await CountsAsync(f, ct);
            var points = await stops.AllAsync(ct);
            var rows = points.Select(p =>
            {
                var c = counts.GetValueOrDefault(CheckpointId(p.Name), new Counts(0, 0, 0, 0));
                return (Point: p, Counts: c, Score: c.Requests + c.Boardings);
            }).ToList();
            var max = rows.Count == 0 ? 0 : rows.Max(r => r.Score);
            return rows.Select(r => new CheckpointDemandView(CheckpointId(r.Point.Name), r.Point.Name, r.Point.Lat, r.Point.Lng,
                    r.Counts.Requests, r.Counts.Successful, r.Counts.Cancelled, r.Counts.Boardings, r.Score, Level(r.Score, max)))
                .ToList();
        }))!;
    }

    // The heatmap for the visible area (south, west, north, east), or all of Dhaka when no area is given.
    public async Task<HeatmapView> HeatmapAsync(DemandFilter f, double[]? bounds, CancellationToken ct)
    {
        var all = await AllCheckpointsAsync(f, ct);
        var inView = bounds is [var s, var w, var n, var e]
            ? all.Where(c => c.Lat >= s && c.Lat <= n && c.Lng >= w && c.Lng <= e).ToList()
            : all;
        return new HeatmapView(f.View(), DateTime.UtcNow, inView.Sum(c => c.Score), all.Count == 0 ? 0 : all.Max(c => c.Score),
            inView.Count(c => c.Score > 0), inView.OrderByDescending(c => c.Score).ThenBy(c => c.Name).ToList());
    }

    // One checkpoint: its demand, the routes that stop there, and how many of their buses are sharing a live
    // position right now (the only operational number that is reliable).
    public async Task<CheckpointDetailView?> CheckpointAsync(string id, DemandFilter f, CancellationToken ct)
    {
        var key = CheckpointId(id);
        var demand = (await AllCheckpointsAsync(f, ct)).FirstOrDefault(c => c.Id == key);
        if (demand is null)
        {
            return null;
        }
        var serving = (await routes.AllAsync(ct))
            .Where(r => r.Stops.Any(s => CheckpointId(s.Name) == key))
            .Select(r => new ServingRouteView(r.Id, r.BusName, r.RouteNumber)).ToList();
        var ids = serving.Select(r => Guid.TryParse(r.RouteId, out var g) ? g : Guid.Empty).Where(g => g != Guid.Empty).ToList();
        return new CheckpointDetailView(demand, serving, await LiveBusesAsync(ids, ct), DateTime.UtcNow, f.View());
    }

    // Buses of these routes whose crew is sharing a fresh live position.
    private async Task<int> LiveBusesAsync(List<Guid> routeIds, CancellationToken ct)
    {
        if (routeIds.Count == 0)
        {
            return 0;
        }
        var since = DateTime.UtcNow.AddSeconds(-liveOptions.Value.DelayedSeconds);
        return await db.LiveLocations.AsNoTracking()
            .Where(l => l.IsSharing && routeIds.Contains(l.BusId) && l.LastUpdatedAt >= since)
            .Select(l => l.IndividualBusId ?? l.BusId).Distinct().CountAsync(ct);
    }

    // Demand by Dhaka hour of day (0–23), for the chart and the peak time. The hour filter is not applied, so the
    // whole day is shown for the chosen dates.
    public async Task<List<HourCountView>> HoursAsync(DemandFilter f, CancellationToken ct)
    {
        var whole = f with { HourFrom = null, HourTo = null };
        var bookings = await Bookings(whole).GroupBy(b => b.CreatedAt.AddHours(6).Hour).Select(g => new { Hour = g.Key, Count = g.Count() }).ToListAsync(ct);
        var boardings = await Boardings(whole).GroupBy(t => t.CreatedAt.AddHours(6).Hour).Select(g => new { Hour = g.Key, Count = g.Count() }).ToListAsync(ct);
        return Enumerable.Range(0, 24)
            .Select(h => new HourCountView(h, bookings.Where(x => x.Hour == h).Sum(x => x.Count) + boardings.Where(x => x.Hour == h).Sum(x => x.Count)))
            .ToList();
    }

    public static int? PeakHour(List<HourCountView> hours)
    {
        var top = hours.OrderByDescending(h => h.Count).ThenBy(h => h.Hour).FirstOrDefault();
        return top is { Count: > 0 } ? top.Hour : null;
    }

    public async Task<TrendView> TrendAsync(DemandFilter f, CancellationToken ct)
    {
        var hours = await HoursAsync(f, ct);
        return new TrendView(f.View(), hours, PeakHour(hours), DateTime.UtcNow);
    }

    // One route: its totals, its busiest checkpoints, its peak hour, and its level compared with the busiest route.
    public async Task<RouteDemandView?> RouteAsync(Guid routeId, DemandFilter f, CancellationToken ct)
    {
        var route = await routes.ByIdAsync(routeId, ct);
        if (route is null)
        {
            return null;
        }
        var mine = f with { RouteId = routeId };
        var counts = await CountsAsync(mine, ct);
        var routeStops = route.Stops.OrderBy(s => s.Order).Select(s => CheckpointId(s.Name)).Distinct().ToHashSet();
        var all = await AllCheckpointsAsync(f with { RouteId = null }, ct);
        var max = counts.Count == 0 ? 0 : counts.Values.Max(c => c.Requests + c.Boardings);
        var top = all.Where(c => routeStops.Contains(c.Id))
            .Select(c =>
            {
                var n = counts.GetValueOrDefault(c.Id, new Counts(0, 0, 0, 0));
                var score = n.Requests + n.Boardings;
                return c with { Requests = n.Requests, Successful = n.Successful, Cancelled = n.Cancelled, Boardings = n.Boardings, Score = score, Level = Level(score, max) };
            })
            .Where(c => c.Score > 0).OrderByDescending(c => c.Score).Take(5).ToList();
        var hours = await HoursAsync(mine, ct);

        // This route's level compares it with the busiest route for the same filters.
        var perRouteBookings = await Bookings(f with { RouteId = null }).GroupBy(b => b.BusId).Select(g => new { Id = g.Key.ToString(), Count = g.Count() }).ToListAsync(ct);
        var perRouteTrips = await Boardings(f with { RouteId = null }).GroupBy(t => t.BusId).Select(g => new { Id = g.Key, Count = g.Count() }).ToListAsync(ct);
        var totals = perRouteBookings.Concat(perRouteTrips).GroupBy(x => x.Id.ToLowerInvariant()).ToDictionary(g => g.Key, g => g.Sum(x => x.Count));
        var routeScore = counts.Values.Sum(c => c.Requests + c.Boardings);
        var routeMax = totals.Count == 0 ? 0 : totals.Values.Max();

        return new RouteDemandView(route.Id, route.BusName, route.RouteNumber,
            counts.Values.Sum(c => c.Requests), counts.Values.Sum(c => c.Successful), counts.Values.Sum(c => c.Cancelled), counts.Values.Sum(c => c.Boardings),
            routeScore, Level(routeScore, routeMax), top, PeakHour(hours), hours, await LiveBusesAsync([routeId], ct), DateTime.UtcNow, mine.View());
    }

    // How well a stop name matches typed text, best first; null when it does not match at all.
    //   0 the same name   1 the name starts with the text   2 the name contains the text
    //   3 every typed word starts a word of the name ("bad link" finds "Badda Link Road")
    //   4 the whole name is inside the text, as words ("Merul Badda" finds the stop "Merul")
    public static int? MatchScore(string name, string query)
    {
        var n = CheckpointId(name);
        var q = CheckpointId(query);
        if (q.Length == 0) return null;
        if (n == q) return 0;
        if (n.StartsWith(q, StringComparison.Ordinal)) return 1;
        if (n.Contains(q, StringComparison.Ordinal)) return 2;
        var nameWords = n.Split(' ');
        var typed = q.Split(' ');
        if (typed.All(w => nameWords.Any(x => x.StartsWith(w, StringComparison.Ordinal)))) return 3;
        if (n.Length >= 4 && $" {q} ".Contains($" {n} ", StringComparison.Ordinal)) return 4;
        return null;
    }

    // Checkpoints (and only checkpoints: real bus stops) matching the text, best matches first.
    public async Task<List<DemandSearchResultView>> SearchAsync(string query, CancellationToken ct) =>
        (await stops.AllAsync(ct))
            .Select(s => (Stop: s, Score: MatchScore(s.Name, query)))
            .Where(x => x.Score is not null)
            // Among names found inside the text, the one typed first comes first ("Merul Badda": Merul, then Badda).
            .OrderBy(x => x.Score).ThenBy(x => x.Score == 4 ? CheckpointId(query).IndexOf(CheckpointId(x.Stop.Name), StringComparison.Ordinal) : 0)
            .ThenBy(x => x.Stop.Name.Length).ThenBy(x => x.Stop.Name)
            .Take(8).Select(x => new DemandSearchResultView("checkpoint", x.Stop.Name, x.Stop.Lat, x.Stop.Lng)).ToList();

    // For drivers: the checkpoints of their assigned routes near a position, busiest first.
    public async Task<List<DriverNearbyDemandView>> NearbyOnRoutesAsync(IReadOnlyCollection<Guid> routeIds, double lat, double lng, double radiusKm,
        DemandFilter f, CancellationToken ct)
    {
        var onRoutes = new HashSet<string>();
        foreach (var id in routeIds)
        {
            if (await routes.ByIdAsync(id, ct) is { } r)
            {
                onRoutes.UnionWith(r.Stops.Select(s => CheckpointId(s.Name)));
            }
        }
        var all = await AllCheckpointsAsync(f, ct);
        var hours = await HoursAsync(f, ct);
        return all.Where(c => onRoutes.Contains(c.Id))
            .Select(c => new DriverNearbyDemandView(c, Math.Round(GeoService.HaversineKm(lat, lng, c.Lat, c.Lng), 2), null))
            .Where(x => x.DistanceKm <= radiusKm)
            .OrderByDescending(x => x.Checkpoint.Score).ThenBy(x => x.DistanceKm)
            .Take(10)
            .Select(x => x with { PeakHour = PeakHour(hours) })
            .ToList();
    }

    // Hourly counts (by Dhaka date and hour) for the last `days` days, for the predictions. Grouped in the database.
    public async Task<Dictionary<DateTime, int>> HourlyHistoryAsync(Guid? routeId, string? checkpointId, int days, DateTime nowUtc, CancellationToken ct)
    {
        var f = new DemandFilter("all", "30d", nowUtc.AddDays(-days), nowUtc, null, null, routeId);
        var bookings = Bookings(f);
        var boardings = Boardings(f);
        List<string>? names = null;
        if (checkpointId is not null)
        {
            names = (await stops.AllAsync(ct)).Where(s => CheckpointId(s.Name) == checkpointId).Select(s => s.Name).ToList();
            bookings = bookings.Where(b => names.Contains(b.PickupName));
            boardings = boardings.Where(t => names.Contains(t.Source));
        }
        var a = await bookings.Select(b => b.CreatedAt.AddHours(6)).GroupBy(d => new { d.Date, d.Hour }).Select(g => new { g.Key.Date, g.Key.Hour, Count = g.Count() }).ToListAsync(ct);
        var b2 = await boardings.Select(t => t.CreatedAt.AddHours(6)).GroupBy(d => new { d.Date, d.Hour }).Select(g => new { g.Key.Date, g.Key.Hour, Count = g.Count() }).ToListAsync(ct);
        var result = new Dictionary<DateTime, int>();
        foreach (var row in a.Concat(b2))
        {
            var slot = DateTime.SpecifyKind(row.Date.Date.AddHours(row.Hour), DateTimeKind.Unspecified); // Dhaka local hour
            result[slot] = result.GetValueOrDefault(slot) + row.Count;
        }
        return result;
    }

    // The oldest demand record of all (bookings or boardings), to know how much history exists.
    public async Task<DateTime?> FirstRecordAsync(CancellationToken ct)
    {
        var booking = await db.BusBookings.AsNoTracking().OrderBy(b => b.CreatedAt).Select(b => (DateTime?)b.CreatedAt).FirstOrDefaultAsync(ct);
        var trip = await db.Trips.AsNoTracking().Where(t => t.IndividualBusId != null).OrderBy(t => t.CreatedAt).Select(t => (DateTime?)t.CreatedAt).FirstOrDefaultAsync(ct);
        return new[] { booking, trip }.Where(d => d is not null).Min();
    }

    // The routes a driver is assigned to now: the only routes whose operational insights they see.
    public Task<List<Guid>> AssignedRoutesAsync(Guid driverId, CancellationToken ct) => db.DriverBusAssignments.AsNoTracking()
        .Where(a => a.DriverId == driverId && a.IsActive).Select(a => a.BusId).Distinct().ToListAsync(ct);

    public static DateTime ToDhaka(DateTime utc) => DateTime.SpecifyKind(utc + DhakaOffset, DateTimeKind.Unspecified);
    public static DateTime ToUtc(DateTime dhaka) => DateTime.SpecifyKind(dhaka - DhakaOffset, DateTimeKind.Utc);
}
