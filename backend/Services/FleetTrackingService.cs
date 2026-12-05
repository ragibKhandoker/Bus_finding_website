using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using SmartCommute.Server.Data;
using SmartCommute.Server.Hubs;
using SmartCommute.Server.Models;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Services;

public record FleetAlertFilter(string? State = null, string? Type = null, Guid? BusId = null, int Page = 1, int PageSize = 20);

// Live fleet tracking for bus owners.
//
//   Owner:  the fleet with each bus's live status, one bus with its route and path, the path history, and alerts.
//   Driver: every accepted GPS update of a linked driver passes through RecordAsync, which keeps the path, watches for
//           route deviation and pushes the change to the owner's dashboard.
//   Links:  the owner asks a verified driver (by e-mail or phone) to drive one of their buses; the driver accepts or
//           declines. Until they accept, the owner sees nothing of them.
//   Monitor: SweepAsync, every MonitorSeconds, raises "GPS offline" and "delayed" alerts (which need no GPS update to
//           happen), ends alerts whose trip is over, and deletes old path points.
//
// Every owner method starts from the signed-in user's approved organisation, so another company's bus looks exactly
// like one that does not exist.
public class FleetTrackingService(AppDbContext db, BusRouteCache routes, IOptions<FleetTrackingOptions> options, FleetNotifier notifier,
    NotificationService notifications)
{
    public const string BusNotFound = "Bus not found.";
    public const string AlertNotFound = "Alert not found.";

    private FleetTrackingOptions O => options.Value;
    public FleetTrackingOptions Settings => O;

    public Task<Guid?> OwnerIdAsync(Guid userId) => db.TransportOwners.AsNoTracking()
        .Where(o => o.UserId == userId && o.VerificationStatus == TransportOwnerStatus.Approved)
        .Select(o => (Guid?)o.Id).FirstOrDefaultAsync();

    private IQueryable<OwnerBus> Fleet(Guid ownerId) => db.OwnerBuses.Where(b => b.TransportOwnerId == ownerId && b.DeletedAt == null);

    // ---- The fleet ----

    public async Task<List<FleetBusView>?> FleetAsync(Guid userId, DateTime now)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId)
        {
            return null;
        }
        var buses = await Fleet(ownerId).AsNoTracking().Include(b => b.AssignedDriver).OrderBy(b => b.RegistrationNumber).ToListAsync();
        return (await StatesAsync(buses, now)).Select(s => s.View).ToList();
    }

    public async Task<FleetBusDetailView?> BusAsync(Guid userId, Guid busId, DateTime now)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId)
        {
            return null;
        }
        var bus = await Fleet(ownerId).AsNoTracking().Include(b => b.AssignedDriver).FirstOrDefaultAsync(b => b.Id == busId);
        if (bus is null)
        {
            return null;
        }
        var state = (await StatesAsync([bus], now))[0];
        var stops = state.Stops.Select((s, i) => new FleetStopView(i, s.Name, s.Lat, s.Lng)).ToList();
        var trail = state.Trip is { Status: DriverTripStatus.InProgress } trip
            ? await db.BusLocationPoints.AsNoTracking().Where(p => p.TripId == trip.Id && p.OwnerBusId == bus.Id)
                .OrderByDescending(p => p.RecordedAt).Take(2000)
                .Select(p => new FleetTrailPoint(p.Latitude, p.Longitude, p.Speed, p.RecordedAt)).ToListAsync()
            : [];
        trail.Reverse();
        return new FleetBusDetailView(state.View, stops, trail);
    }

    // The path of one bus: one trip (default: its latest), or a time range of at most 24 hours.
    public async Task<ServiceResult<List<FleetTrailPoint>>> HistoryAsync(Guid userId, Guid busId, Guid? tripId, DateTime? from, DateTime? to, DateTime now)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId || !await Fleet(ownerId).AnyAsync(b => b.Id == busId))
        {
            return ServiceResult<List<FleetTrailPoint>>.NotFound(BusNotFound);
        }
        var query = db.BusLocationPoints.AsNoTracking().Where(p => p.OwnerBusId == busId);
        if (from is not null || to is not null)
        {
            var end = to ?? now;
            var start = from ?? end.AddHours(-24);
            if (start > end || (end - start).TotalHours > 24)
            {
                return ServiceResult<List<FleetTrailPoint>>.BadRequest("Choose a time range of at most 24 hours.");
            }
            query = query.Where(p => p.RecordedAt >= start && p.RecordedAt <= end);
        }
        else
        {
            var trip = tripId ?? await query.OrderByDescending(p => p.RecordedAt).Select(p => (Guid?)p.TripId).FirstOrDefaultAsync();
            if (trip is null)
            {
                return ServiceResult<List<FleetTrailPoint>>.Ok([]);
            }
            query = query.Where(p => p.TripId == trip);
        }
        var points = await query.OrderBy(p => p.RecordedAt).Take(5000)
            .Select(p => new FleetTrailPoint(p.Latitude, p.Longitude, p.Speed, p.RecordedAt)).ToListAsync();
        return ServiceResult<List<FleetTrailPoint>>.Ok(points);
    }

    // Everything the status of each bus is worked out from, read in a handful of queries for the whole list.
    private sealed record BusState(OwnerBus Bus, DriverTrip? Trip, LiveLocation? Live, List<BusStop> Stops, RouteProgressResult? Progress,
        FleetStatusResult Status, FleetBusView View);

    private async Task<List<BusState>> StatesAsync(List<OwnerBus> buses, DateTime now)
    {
        var linked = buses.Where(b => b.AssignedDriverId is not null && b.DriverLinkStatus == OwnerBusDriverLinkStatus.Accepted).ToList();
        var driverIds = linked.Select(b => b.AssignedDriverId!.Value).Distinct().ToList();
        var soonest = now.AddHours(-12);
        var latest = now.AddHours(12);
        var trips = driverIds.Count == 0 ? [] : await db.DriverTrips.AsNoTracking().Include(t => t.Bus)
            .Where(t => driverIds.Contains(t.DriverId) && (t.Status == DriverTripStatus.InProgress
                || (t.Status == DriverTripStatus.Scheduled && t.ScheduledDeparture >= soonest && t.ScheduledDeparture <= latest)))
            .ToListAsync();
        // The trip in progress, or else the next (or most overdue) scheduled one.
        var tripByDriver = trips.GroupBy(t => t.DriverId).ToDictionary(g => g.Key, g => g
            .OrderBy(t => t.Status == DriverTripStatus.InProgress ? 0 : 1).ThenBy(t => t.ScheduledDeparture).First());
        var activeTripIds = tripByDriver.Values.Where(t => t.Status == DriverTripStatus.InProgress).Select(t => t.Id).ToList();
        var lives = activeTripIds.Count == 0 ? [] : await db.LiveLocations.AsNoTracking().Where(l => activeTripIds.Contains(l.TripId)).ToListAsync();
        var since = now.AddMinutes(-(O.StoppedMinutes + 1));
        var points = activeTripIds.Count == 0 ? [] : await db.BusLocationPoints.AsNoTracking()
            .Where(p => activeTripIds.Contains(p.TripId) && p.RecordedAt >= since)
            .Select(p => new { p.TripId, p.RecordedAt, p.Latitude, p.Longitude, p.Speed }).ToListAsync();
        var busIds = buses.Select(b => b.Id).ToList();
        var alerts = await db.FleetAlerts.AsNoTracking().Where(a => busIds.Contains(a.OwnerBusId) && (a.EndedAt == null || a.ResolvedAt == null))
            .Select(a => new { a.Id, a.OwnerBusId, a.TripId, a.Type, a.EndedAt, a.ResolvedAt, a.StartedAt, a.DistanceMeters }).ToListAsync();

        var stopsByRoute = new Dictionary<(Guid, string), List<BusStop>>();
        var result = new List<BusState>();
        foreach (var bus in buses)
        {
            var accepted = bus.AssignedDriverId is { } driverId && bus.DriverLinkStatus == OwnerBusDriverLinkStatus.Accepted;
            var trip = accepted && tripByDriver.TryGetValue(bus.AssignedDriverId!.Value, out var found) ? found : null;
            var live = trip is { Status: DriverTripStatus.InProgress } ? lives.FirstOrDefault(l => l.TripId == trip.Id) : null;
            var stops = trip is null ? [] : await StopsAsync(stopsByRoute, trip.BusId, trip.Direction);
            var progress = live is { Latitude: { } lat, Longitude: { } lng } ? RouteProgress.Compute(stops, lat, lng) : null;
            var recent = live is null ? [] : points.Where(p => p.TripId == live.TripId)
                .Select(p => new FleetPoint(p.RecordedAt, p.Latitude, p.Longitude, p.Speed)).ToList();
            var status = FleetStatusRules.Compute(new FleetStatusInput(trip?.Status, trip?.ScheduledDeparture, trip?.ScheduledArrival, trip?.ActualDeparture,
                live?.IsSharing ?? false, live?.LastUpdatedAt, live?.Latitude, live?.Longitude, live?.Speed, live?.Accuracy, recent,
                progress?.TravelledKm, progress?.RemainingKm, accepted), now, O);
            var deviation = trip is null ? null : alerts.FirstOrDefault(a => a.OwnerBusId == bus.Id && a.TripId == trip.Id
                && a.Type == FleetAlertTypes.RouteDeviation && a.EndedAt == null);
            var view = new FleetBusView(
                bus.Id, bus.RegistrationNumber, bus.Model, bus.BusType, bus.Status,
                bus.AssignedDriver is { } d && bus.DriverLinkStatus is { } link
                    ? new FleetDriverView(d.Id, d.Name, link, bus.DriverLinkRequestedAt, bus.DriverLinkAcceptedAt) : null,
                trip is null ? null : new FleetTripView(trip.Id, trip.Code, trip.Status, trip.BusId, trip.Bus?.BusName ?? "", trip.Bus?.RouteNumber,
                    trip.Direction, trip.StartStop, trip.EndStop, trip.ScheduledDeparture, trip.ScheduledArrival, trip.ActualDeparture),
                live is { Latitude: { } la, Longitude: { } lo }
                    ? new FleetLocationView(la, lo, live.Speed, live.Heading, live.Accuracy, live.LastUpdatedAt, live.IsSharing) : null,
                status.Status, status.Motion, status.IsDelayed, status.DelayMinutes, status.GpsOffline, status.SecondsSinceFix, status.EstimatedArrival,
                progress is null ? null : FleetProgressView.From(progress),
                new FleetDeviationView(deviation is not null, deviation?.Id, deviation?.StartedAt, deviation?.DistanceMeters,
                    progress?.OffRouteMeters, O.DeviationMeters),
                alerts.Count(a => a.OwnerBusId == bus.Id && a.ResolvedAt == null));
            result.Add(new BusState(bus, trip, live, stops, progress, status, view));
        }
        return result;
    }

    // A route's stops in the trip's travel order, read once per route and direction.
    private async Task<List<BusStop>> StopsAsync(Dictionary<(Guid, string), List<BusStop>> seen, Guid routeId, string direction)
    {
        if (seen.TryGetValue((routeId, direction), out var hit))
        {
            return hit;
        }
        var route = await routes.ByIdAsync(routeId);
        var stops = route is null ? [] : RouteProgress.InTravelOrder(new Bus
        {
            Id = routeId,
            Stops = route.Stops.Select(s => new BusStop { Order = s.Order, Name = s.Name, Lat = s.Lat, Lng = s.Lng }).ToList(),
        }, direction);
        seen[(routeId, direction)] = stops;
        return stops;
    }

    private async Task PushBusAsync(Guid busId, DateTime now)
    {
        var bus = await db.OwnerBuses.AsNoTracking().Include(b => b.AssignedDriver).FirstOrDefaultAsync(b => b.Id == busId && b.DeletedAt == null);
        if (bus is not null)
        {
            await notifier.BusUpdatedAsync(bus.TransportOwnerId, (await StatesAsync([bus], now))[0].View);
        }
    }

    // ---- GPS updates from a linked driver ----

    // Called after a driver's location update was saved (and was not throttled). Keeps the path, checks the route and
    // tells the owner's dashboard. Does nothing for a driver who drives no owner's bus.
    public async Task RecordAsync(Guid driverId, DateTime now)
    {
        var row = await db.LiveLocations.Include(l => l.Trip).FirstOrDefaultAsync(l => l.DriverId == driverId && l.IsSharing);
        if (row?.Trip is not { Status: DriverTripStatus.InProgress } trip)
        {
            return;
        }
        var bus = await db.OwnerBuses.AsNoTracking()
            .Where(b => b.AssignedDriverId == driverId && b.DriverLinkStatus == OwnerBusDriverLinkStatus.Accepted && b.DeletedAt == null)
            .Select(b => new { b.Id, b.TransportOwnerId, b.RegistrationNumber }).FirstOrDefaultAsync();
        if (bus is null)
        {
            if (row.OwnerBusId is not null)
            {
                row.OwnerBusId = null;
                await db.SaveChangesAsync();
            }
            return;
        }
        row.OwnerBusId = bus.Id;
        if (row is not { Latitude: { } lat, Longitude: { } lng, LastUpdatedAt: { } fixAt })
        {
            await db.SaveChangesAsync();
            await PushBusAsync(bus.Id, now);
            return;
        }

        if (FleetStatusRules.KeepPoint(row.LastHistoryAt, row.LastHistoryLatitude, row.LastHistoryLongitude, lat, lng, fixAt, O))
        {
            db.BusLocationPoints.Add(new BusLocationPoint
            {
                OwnerBusId = bus.Id, TripId = trip.Id, Latitude = lat, Longitude = lng, Speed = row.Speed, Accuracy = row.Accuracy,
                Heading = row.Heading, RecordedAt = fixAt,
            });
            row.LastHistoryAt = fixAt;
            row.LastHistoryLatitude = lat;
            row.LastHistoryLongitude = lng;
        }

        // Route deviation: distance from the straight lines between the route's stops.
        FleetAlert? opened = null;
        FleetAlert? changed = null;
        var stops = await StopsAsync([], trip.BusId, trip.Direction);
        if (RouteProgress.Compute(stops, lat, lng) is { } progress)
        {
            row.OffRouteMeters = progress.OffRouteMeters;
            var active = await db.FleetAlerts.FirstOrDefaultAsync(a => a.TripId == trip.Id && a.Type == FleetAlertTypes.RouteDeviation && a.EndedAt == null);
            var step = FleetStatusRules.Deviation(row.OffRouteStreak, progress.OffRouteMeters, active is not null, O);
            row.OffRouteStreak = step.Streak;
            if (step.Open)
            {
                var route = await routes.ByIdAsync(trip.BusId);
                opened = new FleetAlert
                {
                    TransportOwnerId = bus.TransportOwnerId, OwnerBusId = bus.Id, TripId = trip.Id, DriverId = driverId,
                    Type = FleetAlertTypes.RouteDeviation, Latitude = lat, Longitude = lng, DistanceMeters = progress.OffRouteMeters, StartedAt = fixAt,
                    Message = Clip($"Bus {bus.RegistrationNumber} is {progress.OffRouteMeters:0} m away from its route ({route?.BusName ?? "assigned route"})."),
                };
                db.FleetAlerts.Add(opened);
            }
            else if (active is not null)
            {
                if (step.Close)
                {
                    active.EndedAt = fixAt;
                    changed = active;
                }
                else if (progress.OffRouteMeters > (active.DistanceMeters ?? 0))
                {
                    active.DistanceMeters = progress.OffRouteMeters;
                }
            }
        }

        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } && opened is not null)
        {
            // Another update opened the same deviation a moment earlier: keep that one. The rest is saved again.
            db.Entry(opened).State = EntityState.Detached;
            opened = null;
            await db.SaveChangesAsync();
        }
        await PushBusAsync(bus.Id, now);
        foreach (var alert in new[] { opened, changed }.OfType<FleetAlert>())
        {
            await PushAlertAsync(alert.Id);
        }
    }

    // Sharing started or stopped: the dashboard shows it at once rather than at the next check.
    public async Task SharingChangedAsync(Guid driverId, DateTime now)
    {
        var busId = await db.OwnerBuses.AsNoTracking()
            .Where(b => b.AssignedDriverId == driverId && b.DriverLinkStatus == OwnerBusDriverLinkStatus.Accepted && b.DeletedAt == null)
            .Select(b => (Guid?)b.Id).FirstOrDefaultAsync();
        if (busId is { } id)
        {
            await PushBusAsync(id, now);
        }
    }

    private static string Clip(string text) => text.Length <= 300 ? text : text[..300];

    // ---- Alerts ----

    private IQueryable<FleetAlertView> AlertViews(IQueryable<FleetAlert> query) => query.Select(a => new FleetAlertView(
        a.Id, a.Type, a.Message, a.OwnerBusId, a.OwnerBus!.RegistrationNumber, a.Driver != null ? a.Driver.Name : null,
        a.TripId, a.Trip != null ? a.Trip.Bus!.BusName : null, a.Trip != null ? a.Trip.Bus!.RouteNumber : null,
        a.Latitude, a.Longitude, a.DistanceMeters, a.DelayMinutes, a.StartedAt, a.EndedAt, a.EndedAt == null, a.ResolvedAt, a.ResolvedAt != null));

    // state: "open" (not yet resolved by the owner), "resolved", or anything else for all.
    public async Task<(List<FleetAlertView> Items, int Total, int Open)?> AlertsAsync(Guid userId, FleetAlertFilter f)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId)
        {
            return null;
        }
        var query = db.FleetAlerts.AsNoTracking().Where(a => a.TransportOwnerId == ownerId);
        var open = await query.CountAsync(a => a.ResolvedAt == null);
        if (f.State == "open")
        {
            query = query.Where(a => a.ResolvedAt == null);
        }
        else if (f.State == "resolved")
        {
            query = query.Where(a => a.ResolvedAt != null);
        }
        if (f.Type is { Length: > 0 } type)
        {
            query = query.Where(a => a.Type == type);
        }
        if (f.BusId is { } busId)
        {
            query = query.Where(a => a.OwnerBusId == busId);
        }
        var total = await query.CountAsync();
        var items = await AlertViews(query.OrderByDescending(a => a.StartedAt).ThenBy(a => a.Id).Skip((f.Page - 1) * f.PageSize).Take(f.PageSize)).ToListAsync();
        return (items, total, open);
    }

    public async Task<ServiceResult<FleetAlertView>> ResolveAsync(Guid userId, Guid alertId, DateTime now)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId)
        {
            return ServiceResult<FleetAlertView>.NotFound(AlertNotFound);
        }
        var alert = await db.FleetAlerts.FirstOrDefaultAsync(a => a.Id == alertId && a.TransportOwnerId == ownerId);
        if (alert is null)
        {
            return ServiceResult<FleetAlertView>.NotFound(AlertNotFound);
        }
        if (alert.ResolvedAt is null)
        {
            alert.ResolvedAt = now;
            alert.ResolvedById = userId;
            await db.SaveChangesAsync();
        }
        var view = await AlertViews(db.FleetAlerts.AsNoTracking().Where(a => a.Id == alertId)).FirstAsync();
        await notifier.AlertAsync(ownerId, view);
        await PushBusAsync(alert.OwnerBusId, now);
        return ServiceResult<FleetAlertView>.Ok(view, "Alert marked as resolved.");
    }

    private async Task PushAlertAsync(Guid alertId)
    {
        var view = await AlertViews(db.FleetAlerts.AsNoTracking().Where(a => a.Id == alertId)).FirstOrDefaultAsync();
        var ownerId = await db.FleetAlerts.AsNoTracking().Where(a => a.Id == alertId).Select(a => a.TransportOwnerId).FirstOrDefaultAsync();
        if (view is not null)
        {
            await notifier.AlertAsync(ownerId, view);
        }
    }

    // ---- Monitor ----

    private static DateTime lastCleanup = DateTime.MinValue;
    private static readonly Dictionary<Guid, string> LastPushed = [];
    private static readonly Lock LastPushedLock = new();

    // GPS offline and delays happen without any GPS update arriving, so they are checked here. Returns the number of
    // alerts raised.
    public async Task<int> SweepAsync(DateTime now, CancellationToken ct = default)
    {
        var raised = new List<Guid>();
        var ended = new List<Guid>();

        // Alerts whose trip is over (completed, cancelled, missed) or gone end with it.
        var finished = await db.FleetAlerts.Where(a => a.EndedAt == null
                && (a.TripId == null || (a.Trip!.Status != DriverTripStatus.InProgress && a.Trip.Status != DriverTripStatus.Scheduled)))
            .ToListAsync(ct);
        foreach (var alert in finished)
        {
            alert.EndedAt = now;
            ended.Add(alert.Id);
        }

        var buses = await db.OwnerBuses.AsNoTracking().Include(b => b.AssignedDriver)
            .Where(b => b.DeletedAt == null && b.AssignedDriverId != null && b.DriverLinkStatus == OwnerBusDriverLinkStatus.Accepted)
            .ToListAsync(ct);
        var states = new List<BusState>();
        foreach (var group in buses.GroupBy(b => b.TransportOwnerId))
        {
            states.AddRange(await StatesAsync(group.ToList(), now));
        }
        var tripIds = states.Where(s => s.Trip is not null).Select(s => s.Trip!.Id).ToList();
        var active = await db.FleetAlerts.Where(a => a.EndedAt == null && a.TripId != null && tripIds.Contains(a.TripId.Value)
            && (a.Type == FleetAlertTypes.GpsOffline || a.Type == FleetAlertTypes.Delayed)).ToListAsync(ct);

        foreach (var s in states)
        {
            if (s.Trip is not { } trip)
            {
                continue;
            }
            var offlineFor = s.Status.SecondsSinceFix ?? (int)(now - (s.Live?.StartedAt ?? trip.ActualDeparture ?? now)).TotalSeconds;
            var offline = active.FirstOrDefault(a => a.TripId == trip.Id && a.Type == FleetAlertTypes.GpsOffline);
            if (s.Status.GpsOffline && offlineFor >= O.OfflineAlertSeconds && offline is null)
            {
                var alert = NewAlert(s, FleetAlertTypes.GpsOffline, now,
                    $"Bus {s.Bus.RegistrationNumber} has sent no location for {Math.Max(1, offlineFor / 60)} min during trip {trip.Code}.");
                alert.Latitude = s.Live?.Latitude;
                alert.Longitude = s.Live?.Longitude;
                raised.Add(alert.Id);
            }
            else if (!s.Status.GpsOffline && offline is not null)
            {
                offline.EndedAt = now;
                ended.Add(offline.Id);
            }

            var delay = active.FirstOrDefault(a => a.TripId == trip.Id && a.Type == FleetAlertTypes.Delayed);
            if (s.Status.IsDelayed && delay is null)
            {
                var alert = NewAlert(s, FleetAlertTypes.Delayed, now, trip.Status == DriverTripStatus.Scheduled
                    ? $"Bus {s.Bus.RegistrationNumber} has not started trip {trip.Code}; it was due to leave {s.Status.DelayMinutes} min ago."
                    : $"Bus {s.Bus.RegistrationNumber} is about {s.Status.DelayMinutes} min behind schedule on trip {trip.Code}.");
                alert.DelayMinutes = s.Status.DelayMinutes;
                alert.Latitude = s.Live?.Latitude;
                alert.Longitude = s.Live?.Longitude;
                raised.Add(alert.Id);
            }
            else if (s.Status.IsDelayed && delay is not null && s.Status.DelayMinutes > (delay.DelayMinutes ?? 0))
            {
                delay.DelayMinutes = s.Status.DelayMinutes;
            }
            else if (!s.Status.IsDelayed && delay is not null)
            {
                delay.EndedAt = now;
                ended.Add(delay.Id);
            }
        }

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // A second server instance raised the same alert at the same moment; this round's changes wait for the next.
            db.ChangeTracker.Clear();
            return 0;
        }

        if (now - lastCleanup > TimeSpan.FromHours(1))
        {
            lastCleanup = now;
            var cutoff = now.AddDays(-Math.Max(1, O.HistoryRetentionDays));
            await db.BusLocationPoints.Where(p => p.RecordedAt < cutoff).ExecuteDeleteAsync(ct);
        }

        // Tell dashboards about buses whose status changed since the last check, and about every alert raised or ended.
        foreach (var s in states)
        {
            var key = $"{s.View.Status}|{s.View.IsDelayed}|{s.View.GpsOffline}|{s.View.Trip?.Id}|{s.View.Trip?.Status}";
            bool changed;
            lock (LastPushedLock)
            {
                changed = !LastPushed.TryGetValue(s.Bus.Id, out var last) || last != key;
                LastPushed[s.Bus.Id] = key;
            }
            if (changed || raised.Count > 0 || ended.Count > 0)
            {
                await notifier.BusUpdatedAsync(s.Bus.TransportOwnerId, s.View);
            }
        }
        foreach (var id in raised.Concat(ended))
        {
            await PushAlertAsync(id);
        }
        return raised.Count;
    }

    private FleetAlert NewAlert(BusState s, string type, DateTime now, string message)
    {
        var alert = new FleetAlert
        {
            Id = Guid.NewGuid(), TransportOwnerId = s.Bus.TransportOwnerId, OwnerBusId = s.Bus.Id, TripId = s.Trip?.Id, DriverId = s.Bus.AssignedDriverId,
            Type = type, StartedAt = now, Message = Clip(message),
        };
        db.FleetAlerts.Add(alert);
        return alert;
    }

    // ---- Driver links (owner side) ----

    // An approved, active driver account with this e-mail or Bangladesh mobile number.
    private async Task<User?> FindDriverAsync(string? contact)
    {
        var text = contact?.Trim() ?? "";
        if (text.Length is 0 or > 255)
        {
            return null;
        }
        IQueryable<DriverProfile> profiles = db.DriverProfiles.Include(p => p.User)
            .Where(p => p.VerificationStatus == DriverVerificationStatus.Approved && p.AccountStatus == DriverAccountStatus.Active);
        if (text.Contains('@'))
        {
            var email = text.ToLowerInvariant();
            profiles = profiles.Where(p => p.User!.Email == email);
        }
        else if (DriverRules.NormalizePhone(text) is { } phone)
        {
            profiles = profiles.Where(p => p.User!.Phone == phone);
        }
        else
        {
            return null;
        }
        return (await profiles.FirstOrDefaultAsync())?.User;
    }

    public async Task<ServiceResult<FleetBusView>> RequestDriverAsync(Guid userId, Guid busId, string? contact, DateTime now)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId)
        {
            return ServiceResult<FleetBusView>.NotFound(BusNotFound);
        }
        var bus = await Fleet(ownerId).Include(b => b.TransportOwner).FirstOrDefaultAsync(b => b.Id == busId);
        if (bus is null)
        {
            return ServiceResult<FleetBusView>.NotFound(BusNotFound);
        }
        if (bus.AssignedDriverId is not null)
        {
            return ServiceResult<FleetBusView>.Conflict("This bus already has a driver. Remove them first to link someone else.");
        }
        if (string.IsNullOrWhiteSpace(contact))
        {
            return ServiceResult<FleetBusView>.BadRequest("Enter the driver's e-mail address or mobile number.");
        }
        var driver = await FindDriverAsync(contact);
        if (driver is null)
        {
            return ServiceResult<FleetBusView>.NotFound("No verified driver uses that e-mail address or mobile number. Check it, or ask the driver to finish their verification.");
        }
        if (await db.OwnerBuses.AnyAsync(b => b.AssignedDriverId == driver.Id && b.DeletedAt == null))
        {
            return ServiceResult<FleetBusView>.Conflict("This driver is already linked to a bus. They can leave it from their driver dashboard.");
        }
        bus.AssignedDriverId = driver.Id;
        bus.DriverLinkStatus = OwnerBusDriverLinkStatus.Pending;
        bus.DriverLinkRequestedAt = now;
        bus.DriverLinkAcceptedAt = null;
        bus.UpdatedAt = now;
        notifications.Notify(driver.Id, "Bus driver request",
            $"{bus.TransportOwner!.OrganizationName} asks you to drive bus {bus.RegistrationNumber}. If you accept, they will see your location while you share it during trips.",
            actionUrl: "/driver/dashboard", relatedId: bus.Id);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            return ServiceResult<FleetBusView>.Conflict("This driver is already linked to a bus. They can leave it from their driver dashboard.");
        }
        return ServiceResult<FleetBusView>.Ok(await ViewAsync(bus.Id, now), $"Request sent to {driver.Name}. They will appear here once they accept.");
    }

    public async Task<ServiceResult<FleetBusView>> RemoveDriverAsync(Guid userId, Guid busId, DateTime now)
    {
        if (await OwnerIdAsync(userId) is not { } ownerId)
        {
            return ServiceResult<FleetBusView>.NotFound(BusNotFound);
        }
        var bus = await Fleet(ownerId).Include(b => b.TransportOwner).FirstOrDefaultAsync(b => b.Id == busId);
        if (bus is null)
        {
            return ServiceResult<FleetBusView>.NotFound(BusNotFound);
        }
        if (bus.AssignedDriverId is { } driverId)
        {
            notifications.Notify(driverId, "Removed from a bus",
                $"{bus.TransportOwner!.OrganizationName} removed you as the driver of bus {bus.RegistrationNumber}. They no longer see your location.",
                actionUrl: "/driver/dashboard", relatedId: bus.Id);
            Unlink(bus, now);
            await db.SaveChangesAsync();
            await PushBusAsync(bus.Id, now);
        }
        return ServiceResult<FleetBusView>.Ok(await ViewAsync(bus.Id, now), "The driver was removed from this bus.");
    }

    private static void Unlink(OwnerBus bus, DateTime now)
    {
        bus.AssignedDriverId = null;
        bus.DriverLinkStatus = null;
        bus.DriverLinkRequestedAt = null;
        bus.DriverLinkAcceptedAt = null;
        bus.UpdatedAt = now;
    }

    private async Task<FleetBusView> ViewAsync(Guid busId, DateTime now)
    {
        var bus = await db.OwnerBuses.AsNoTracking().Include(b => b.AssignedDriver).FirstAsync(b => b.Id == busId);
        return (await StatesAsync([bus], now))[0].View;
    }

    // ---- Driver links (driver side) ----

    public Task<List<DriverOwnerLinkView>> DriverLinksAsync(Guid driverId) => db.OwnerBuses.AsNoTracking()
        .Where(b => b.AssignedDriverId == driverId && b.DeletedAt == null)
        .Select(b => new DriverOwnerLinkView(b.Id, b.RegistrationNumber, b.Model, b.TransportOwner!.OrganizationName, b.DriverLinkStatus ?? "",
            b.DriverLinkRequestedAt, b.DriverLinkAcceptedAt))
        .ToListAsync();

    public async Task<ServiceResult<DriverOwnerLinkView?>> RespondAsync(Guid driverId, Guid busId, bool accept, DateTime now)
    {
        var bus = await db.OwnerBuses.Include(b => b.TransportOwner)
            .FirstOrDefaultAsync(b => b.Id == busId && b.AssignedDriverId == driverId && b.DeletedAt == null);
        if (bus is null)
        {
            return ServiceResult<DriverOwnerLinkView?>.NotFound("This request is no longer open.");
        }
        if (bus.DriverLinkStatus != OwnerBusDriverLinkStatus.Pending)
        {
            return ServiceResult<DriverOwnerLinkView?>.Conflict("You already answered this request.");
        }
        var driverName = await db.Users.Where(u => u.Id == driverId).Select(u => u.Name).FirstAsync();
        if (accept)
        {
            bus.DriverLinkStatus = OwnerBusDriverLinkStatus.Accepted;
            bus.DriverLinkAcceptedAt = now;
            bus.UpdatedAt = now;
        }
        else
        {
            Unlink(bus, now);
        }
        notifications.Notify(bus.TransportOwner!.UserId, accept ? "Driver accepted" : "Driver declined",
            accept ? $"{driverName} is now the driver of bus {bus.RegistrationNumber}. You will see the bus live while they share their location during trips."
                   : $"{driverName} declined to drive bus {bus.RegistrationNumber}.",
            actionUrl: "/bus-owner/fleet", relatedId: bus.Id);
        await db.SaveChangesAsync();
        await PushBusAsync(bus.Id, now);
        return ServiceResult<DriverOwnerLinkView?>.Ok(accept
            ? new DriverOwnerLinkView(bus.Id, bus.RegistrationNumber, bus.Model, bus.TransportOwner.OrganizationName, bus.DriverLinkStatus!, bus.DriverLinkRequestedAt, bus.DriverLinkAcceptedAt)
            : null, accept ? "You are now the driver of this bus." : "Request declined.");
    }

    public async Task<ServiceResult<bool>> LeaveAsync(Guid driverId, Guid busId, DateTime now)
    {
        var bus = await db.OwnerBuses.Include(b => b.TransportOwner)
            .FirstOrDefaultAsync(b => b.Id == busId && b.AssignedDriverId == driverId && b.DeletedAt == null);
        if (bus is null)
        {
            return ServiceResult<bool>.NotFound("You are not linked to this bus.");
        }
        var driverName = await db.Users.Where(u => u.Id == driverId).Select(u => u.Name).FirstAsync();
        notifications.Notify(bus.TransportOwner!.UserId, "Driver left a bus", $"{driverName} is no longer the driver of bus {bus.RegistrationNumber}.",
            actionUrl: "/bus-owner/fleet", relatedId: bus.Id);
        Unlink(bus, now);
        await db.SaveChangesAsync();
        await PushBusAsync(bus.Id, now);
        return ServiceResult<bool>.Ok(true, "You left this bus. Its owner no longer sees your location.");
    }
}

// Runs the fleet check every FleetTracking:MonitorSeconds.
public class FleetMonitorHostedService(IServiceScopeFactory scopes, IOptions<FleetTrackingOptions> options, ILogger<FleetMonitorHostedService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.MonitorEnabled)
        {
            return;
        }
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(Math.Max(10, options.Value.MonitorSeconds)));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                await scope.ServiceProvider.GetRequiredService<FleetTrackingService>().SweepAsync(DateTime.UtcNow, stoppingToken);
            }
            catch (Exception ex) when (!stoppingToken.IsCancellationRequested)
            {
                logger.LogWarning(ex, "Fleet tracking check failed; it will try again.");
            }
        }
    }
}
