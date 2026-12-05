using SmartCommute.Server.Models;
using SmartCommute.Server.Services;

namespace SmartCommute.Server.ViewModels;

// Live fleet tracking: what the bus owner's dashboard reads. The driver appears by name only; their phone, e-mail,
// licence and other private details are never sent to the owner.

public record FleetDriverView(Guid Id, string Name, string LinkStatus, DateTime? RequestedAt, DateTime? AcceptedAt);

public record FleetTripView(Guid Id, string Code, string Status, Guid RouteId, string RouteName, string? RouteNumber, string Direction,
    string From, string To, DateTime ScheduledDeparture, DateTime ScheduledArrival, DateTime? ActualDeparture);

public record FleetLocationView(double Lat, double Lng, double? Speed, double? Heading, double? Accuracy, DateTime? LastUpdatedAt, bool IsSharing);

public record FleetStopView(int Order, string Name, double Lat, double Lng);

public record FleetProgressView(double Percent, double TotalKm, double TravelledKm, double RemainingKm, double OffRouteMeters, bool OnRoute,
    string? LastPassedStop, string? NextStop, string? CurrentStop, int RemainingStops)
{
    public static FleetProgressView From(RouteProgressResult p) => new(p.Percent, p.TotalKm, p.TravelledKm, p.RemainingKm, p.OffRouteMeters, p.OnRoute,
        p.LastPassedStop?.Name, p.NextStop?.Name, p.CurrentStop?.Name, p.RemainingStops.Count);
}

public record FleetDeviationView(bool Active, Guid? AlertId, DateTime? Since, double? DistanceMeters, double? CurrentMeters, double ThresholdMeters);

public record FleetBusView(
    Guid Id, string RegistrationNumber, string Model, string BusType, string BusStatus,
    FleetDriverView? Driver, FleetTripView? Trip, FleetLocationView? Location,
    string Status, string? Motion, bool IsDelayed, int? DelayMinutes, bool GpsOffline, int? SecondsSinceUpdate, DateTime? EstimatedArrival,
    FleetProgressView? Progress, FleetDeviationView Deviation, int UnresolvedAlerts);

public record FleetBusDetailView(FleetBusView Bus, List<FleetStopView> Stops, List<FleetTrailPoint> Trail);

public record FleetTrailPoint(double Lat, double Lng, double? Speed, DateTime At);

public record FleetStatsView(int Total, int Running, int Stopped, int Delayed, int GpsOffline, int Scheduled, int Idle, int NoDriver)
{
    public static FleetStatsView From(IReadOnlyCollection<FleetBusView> buses)
    {
        int Count(string status) => buses.Count(b => b.Status == status);
        return new FleetStatsView(buses.Count, Count(FleetBusStatus.Running), Count(FleetBusStatus.Stopped), Count(FleetBusStatus.Delayed),
            Count(FleetBusStatus.GpsOffline), Count(FleetBusStatus.Scheduled), Count(FleetBusStatus.Idle), Count(FleetBusStatus.NoDriver));
    }
}

public record FleetAlertView(Guid Id, string Type, string Message, Guid BusId, string RegistrationNumber, string? DriverName,
    Guid? TripId, string? RouteName, string? RouteNumber, double? Lat, double? Lng, double? DistanceMeters, int? DelayMinutes,
    DateTime StartedAt, DateTime? EndedAt, bool Ongoing, DateTime? ResolvedAt, bool Resolved);

// The driver's side of a link: which owner's bus asked for them, or which one they drive.
public record DriverOwnerLinkView(Guid BusId, string RegistrationNumber, string Model, string OrganizationName, string LinkStatus,
    DateTime? RequestedAt, DateTime? AcceptedAt);

public class OwnerDriverLinkRequest
{
    // The driver's e-mail address or Bangladesh mobile number, as they registered it.
    public string? Contact { get; set; }
}

public class DriverLinkResponseRequest
{
    public bool Accept { get; set; }
}
