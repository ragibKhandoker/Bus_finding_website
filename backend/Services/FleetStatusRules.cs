using SmartCommute.Server.Models;

namespace SmartCommute.Server.Services;

// The status a bus owner sees for each bus.
public static class FleetBusStatus
{
    // No driver has accepted a link to this bus, so it cannot be followed.
    public const string NoDriver = "NO_DRIVER";

    // The driver has no trip in progress or coming up today.
    public const string Idle = "IDLE";

    // A trip is coming up and is not late to start.
    public const string Scheduled = "SCHEDULED";

    public const string Running = "RUNNING";
    public const string Stopped = "STOPPED";
    public const string Delayed = "DELAYED";

    // A trip is in progress but no recent position has arrived (sharing off, or the phone lost GPS or signal).
    public const string GpsOffline = "GPS_OFFLINE";

    public static readonly string[] All = [Running, Stopped, Delayed, GpsOffline, Scheduled, Idle, NoDriver];
}

// One point of the bus's recent path.
public record FleetPoint(DateTime At, double Lat, double Lng, double? Speed);

// The trip and position facts the status is worked out from.
public record FleetStatusInput(
    string? TripStatus, DateTime? ScheduledDeparture, DateTime? ScheduledArrival, DateTime? ActualDeparture,
    bool IsSharing, DateTime? LastFixAt, double? Lat, double? Lng, double? Speed, double? Accuracy,
    IReadOnlyList<FleetPoint> RecentPoints, double? TravelledKm, double? RemainingKm, bool HasDriver);

public record FleetStatusResult(string Status, string? Motion, bool IsDelayed, int? DelayMinutes, bool GpsOffline, DateTime? EstimatedArrival,
    int? SecondsSinceFix);

// What a GPS fix means for a route deviation that may be going on.
public record DeviationStep(int Streak, bool Open, bool Close);

// Pure rules (no database), so they can be tested on their own.
public static class FleetStatusRules
{
    public static FleetStatusResult Compute(FleetStatusInput i, DateTime now, FleetTrackingOptions o)
    {
        var secondsSinceFix = i.LastFixAt is { } fixAt ? (int?)Math.Max(0, (int)(now - fixAt).TotalSeconds) : null;
        if (!i.HasDriver)
        {
            return new FleetStatusResult(FleetBusStatus.NoDriver, null, false, null, false, null, secondsSinceFix);
        }
        if (i.TripStatus == DriverTripStatus.Scheduled && i.ScheduledDeparture is { } departure)
        {
            // Not started yet: late to start counts as delayed. No GPS is expected before the trip starts.
            var late = (int)Math.Floor((now - departure).TotalMinutes);
            return late >= o.DelayMinutes
                ? new FleetStatusResult(FleetBusStatus.Delayed, null, true, late, false, null, secondsSinceFix)
                : new FleetStatusResult(FleetBusStatus.Scheduled, null, false, null, false, null, secondsSinceFix);
        }
        if (i.TripStatus != DriverTripStatus.InProgress)
        {
            return new FleetStatusResult(FleetBusStatus.Idle, null, false, null, false, null, secondsSinceFix);
        }

        var offline = !i.IsSharing || i.Lat is null || i.Lng is null || secondsSinceFix is null || secondsSinceFix > o.OfflineSeconds;
        var (delay, eta) = Delay(i, now, o);
        var delayed = delay is { } d && d >= o.DelayMinutes;
        if (offline)
        {
            // Never "stopped" without a fresh position: the bus may well be moving with its GPS off.
            return new FleetStatusResult(FleetBusStatus.GpsOffline, null, delayed, delay, true, eta, secondsSinceFix);
        }
        var motion = Motion(i, now, o);
        return new FleetStatusResult(delayed ? FleetBusStatus.Delayed : motion, motion, delayed, delay, false, eta, secondsSinceFix);
    }

    // RUNNING or STOPPED. Stopped only after the bus stayed within StationaryMeters (or its GPS accuracy, if worse)
    // for StoppedMinutes with no speed reported, so a red light or a few metres of GPS drift never flip it.
    public static string Motion(FleetStatusInput i, DateTime now, FleetTrackingOptions o)
    {
        if (i.Speed is { } speed && speed > o.MovingSpeedKmh)
        {
            return FleetBusStatus.Running;
        }
        if (i.Lat is not { } lat || i.Lng is not { } lng)
        {
            return FleetBusStatus.Running;
        }
        var windowStart = now.AddMinutes(-o.StoppedMinutes);
        var points = i.RecentPoints.Where(p => p.At >= windowStart.AddMinutes(-1)).ToList();
        // The window is covered only when there is a point from its start or earlier.
        if (points.Count == 0 || points.Min(p => p.At) > windowStart)
        {
            return FleetBusStatus.Running;
        }
        var radius = Math.Max(o.StationaryMeters, Math.Min(150, i.Accuracy ?? 0));
        var stayed = points.All(p => GeoService.HaversineKm(p.Lat, p.Lng, lat, lng) * 1000 <= radius && (p.Speed ?? 0) <= o.MovingSpeedKmh);
        return stayed ? FleetBusStatus.Stopped : FleetBusStatus.Running;
    }

    // Minutes behind schedule (0 or more), and the arrival estimate when there is enough driving to base it on.
    public static (int? Minutes, DateTime? Eta) Delay(FleetStatusInput i, DateTime now, FleetTrackingOptions o)
    {
        DateTime? eta = null;
        if (i.ActualDeparture is { } left && i.TravelledKm is { } travelled && i.RemainingKm is { } remaining
            && travelled >= o.EtaMinTravelledKm && (now - left).TotalMinutes >= o.EtaMinMinutes)
        {
            // The trip's own average speed so far, which already includes Dhaka traffic and stops.
            var kmh = Math.Max(3, travelled / (now - left).TotalHours);
            eta = now.AddHours(remaining / kmh);
        }
        var candidates = new List<double>();
        if (i.ScheduledArrival is { } due)
        {
            if (now > due)
            {
                candidates.Add((now - due).TotalMinutes);
            }
            if (eta is { } e)
            {
                candidates.Add((e - due).TotalMinutes);
            }
        }
        // Without an estimate, a late start is the best sign of a late trip.
        if (eta is null && i.ActualDeparture is { } actual && i.ScheduledDeparture is { } planned)
        {
            candidates.Add((actual - planned).TotalMinutes);
        }
        if (candidates.Count == 0)
        {
            return (null, eta);
        }
        return ((int)Math.Max(0, Math.Floor(candidates.Max())), eta);
    }

    // A route deviation needs DeviationFixes fixes in a row beyond DeviationMeters to start, and ends only once the bus
    // is back within DeviationReturnRatio of that distance. In between nothing changes, so a bus driving along the edge
    // of the threshold neither raises nor ends alerts again and again. "active" says whether one is going on already.
    public static DeviationStep Deviation(int streak, double offRouteMeters, bool active, FleetTrackingOptions o)
    {
        if (offRouteMeters > o.DeviationMeters)
        {
            var next = streak + 1;
            return new DeviationStep(next, !active && next >= Math.Max(1, o.DeviationFixes), false);
        }
        if (offRouteMeters <= o.DeviationMeters * o.DeviationReturnRatio)
        {
            return new DeviationStep(0, false, active);
        }
        return new DeviationStep(streak, false, false);
    }

    // Whether a new path point should be kept.
    public static bool KeepPoint(DateTime? lastAt, double? lastLat, double? lastLng, double lat, double lng, DateTime now, FleetTrackingOptions o)
    {
        if (lastAt is not { } at || lastLat is not { } la || lastLng is not { } lo)
        {
            return true;
        }
        if ((now - at).TotalSeconds >= o.HistoryEverySeconds)
        {
            return true;
        }
        return GeoService.HaversineKm(la, lo, lat, lng) * 1000 >= o.HistoryEveryMeters;
    }
}
