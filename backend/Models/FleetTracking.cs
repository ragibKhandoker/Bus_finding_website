using System.ComponentModel.DataAnnotations;

namespace SmartCommute.Server.Models;

// Live Fleet Tracking (bus owner). An owner follows the buses of their own organisation on a map.
//
// How a bus is followed: the owner links one verified driver to one of their buses (OwnerBus.AssignedDriverId) and the
// driver accepts. From then on, whenever that driver has a trip in progress (DriverTrip, scheduled by an admin on the
// driver's assigned route) and shares their location (LiveLocation, F23), the position belongs to that owner bus. The
// route comes from the trip, so the owner never has to pick one that could disagree with the schedule.
//
// Nothing here duplicates the existing rows: the live position stays in LiveLocation (one row per trip). This file adds
// the thinned position history of fleet buses and the owner's alerts.

public static class OwnerBusDriverLinkStatus
{
    // The owner asked; the driver has not answered yet. Nothing is shared with the owner.
    public const string Pending = "PENDING";

    // The driver accepted: the owner sees this driver's position during trips.
    public const string Accepted = "ACCEPTED";

    public static readonly string[] All = [Pending, Accepted];
}

public static class FleetAlertTypes
{
    // The bus went further from its route than the configured distance.
    public const string RouteDeviation = "ROUTE_DEVIATION";

    // A trip is in progress but no position has arrived for a while.
    public const string GpsOffline = "GPS_OFFLINE";

    // The trip is running behind its schedule.
    public const string Delayed = "DELAYED";

    public static readonly string[] All = [RouteDeviation, GpsOffline, Delayed];
}

// One point of a fleet bus's path during a trip. Written at most every few seconds or metres (see
// FleetTrackingOptions), only for buses linked to an owner, and removed after the retention period.
public class BusLocationPoint
{
    public long Id { get; set; }

    public Guid OwnerBusId { get; set; }
    public OwnerBus? OwnerBus { get; set; }

    public Guid TripId { get; set; }
    public DriverTrip? Trip { get; set; }

    public double Latitude { get; set; }
    public double Longitude { get; set; }

    // km/h, metres and degrees, as the driver's device reported them.
    public double? Speed { get; set; }
    public double? Accuracy { get; set; }
    public double? Heading { get; set; }

    public DateTime RecordedAt { get; set; } = DateTime.UtcNow;
}

// Something the owner should know about one of their buses. One row per continuous event: while an alert of a type is
// still going on for a trip (EndedAt is null) no second one of that type is made for it, so a bus that stays off its
// route raises one alert, not one per GPS update. The owner can mark it resolved at any time (ResolvedAt); the event
// itself ends on its own when the bus is back on route, GPS returns, or the trip ends (EndedAt).
public class FleetAlert
{
    public Guid Id { get; set; }

    // The organisation that sees the alert. Copied from the bus, so a list is one indexed read.
    public Guid TransportOwnerId { get; set; }
    public TransportOwner? TransportOwner { get; set; }

    public Guid OwnerBusId { get; set; }
    public OwnerBus? OwnerBus { get; set; }

    public Guid? TripId { get; set; }
    public DriverTrip? Trip { get; set; }

    public Guid? DriverId { get; set; }
    public User? Driver { get; set; }

    [MaxLength(20)]
    public string Type { get; set; } = FleetAlertTypes.RouteDeviation;

    // Where it happened (route deviation: the first position off the route; GPS offline: the last known position).
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }

    // Route deviation: the furthest the bus was from its route, in metres.
    public double? DistanceMeters { get; set; }

    // Delayed: how many minutes behind schedule, the largest seen.
    public int? DelayMinutes { get; set; }

    [MaxLength(300)]
    public string Message { get; set; } = "";

    public DateTime StartedAt { get; set; } = DateTime.UtcNow;

    // When the condition stopped (back on route, GPS back, trip over). Null while it is still going on.
    public DateTime? EndedAt { get; set; }

    public DateTime? ResolvedAt { get; set; }
    public Guid? ResolvedById { get; set; }
}
