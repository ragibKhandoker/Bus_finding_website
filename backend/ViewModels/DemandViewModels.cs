namespace SmartCommute.Server.ViewModels;

// Bus demand heatmap and predictions. Every number is counted from real bookings and boardings; nothing is made up.

// Demand at one checkpoint (a bus stop) for the chosen filters.
//   Requests    pickup bookings made at this checkpoint
//   Successful  of those, accepted, boarded or completed
//   Cancelled   of those, cancelled by the passenger or the crew
//   Boardings   passengers who boarded a bus here (Board in the app)
//   Score       Requests + Boardings: the demand the level is worked out from
//   Level       very-high, high, medium, low, or none (no demand recorded)
public record CheckpointDemandView(string Id, string Name, double Lat, double Lng, int Requests, int Successful, int Cancelled, int Boardings,
    int Score, string Level);

public record DemandFilterView(string Time, string Range, string? RouteId, DateTime FromUtc, DateTime ToUtc, string? HourWindow);

public record HeatmapView(DemandFilterView Filter, DateTime UpdatedAt, int TotalScore, int MaxScore, int CheckpointsWithDemand, List<CheckpointDemandView> Checkpoints);

public record ServingRouteView(string RouteId, string BusName, string? RouteNumber);

public record CheckpointDetailView(CheckpointDemandView Demand, List<ServingRouteView> Routes, int? LiveBuses, DateTime UpdatedAt, DemandFilterView Filter);

public record HourCountView(int Hour, int Count);

public record RouteDemandView(string RouteId, string BusName, string? RouteNumber, int Requests, int Successful, int Cancelled, int Boardings, int Score,
    string Level, List<CheckpointDemandView> TopCheckpoints, int? PeakHour, List<HourCountView> Hours, int? LiveBuses, DateTime UpdatedAt, DemandFilterView Filter);

public record TrendView(DemandFilterView Filter, List<HourCountView> Hours, int? PeakHour, DateTime UpdatedAt);

// One forecast window. Expected is the average of the same weekday and hours over past weeks (not a guess); Low and
// High are the smallest and largest of those weeks. No accuracy or confidence is claimed.
public record PredictionWindowView(string Key, string Label, DateTime FromUtc, DateTime ToUtc, bool Sufficient, double? Expected, int? Low, int? High,
    int WeeksUsed, string? Message);

public record PredictionView(string Scope, string? ScopeName, string Method, List<PredictionWindowView> Windows, DateTime UpdatedAt);

public record DemandSearchResultView(string Kind, string Name, double Lat, double Lng);

public record DriverNearbyDemandView(CheckpointDemandView Checkpoint, double DistanceKm, int? PeakHour);
