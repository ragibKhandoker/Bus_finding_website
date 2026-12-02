using System.ComponentModel.DataAnnotations;
using SmartCommute.Server.Models;
using SmartCommute.Server.Services;

namespace SmartCommute.Server.ViewModels;

// F20: Missed Boarding Assistant requests and responses. Ids are Guids (the project's key type). Times are UTC ISO
// strings. Nothing here ever names another passenger: predictions and insights are aggregates only.

public class StartBoardingSessionRequest
{
    [Required(ErrorMessage = "Choose a bus.")]
    public Guid? BusId { get; set; }

    [Required(ErrorMessage = "Choose the stop where you are waiting.")]
    public Guid? StopId { get; set; }

    // FORWARD (towards the route's last stop) or RETURN. Defaults to FORWARD.
    public string? Direction { get; set; }

    // Tell me when my bus is close (default on).
    public bool? NotifyOnApproach { get; set; }
}

public class BoardingNotifyRequest
{
    [Required(ErrorMessage = "Say whether to send bus alerts.")]
    public bool? NotifyOnApproach { get; set; }
}

public class SubmitBoardingReportRequest
{
    [Required(ErrorMessage = "The boarding session is missing.")]
    public Guid? SessionId { get; set; }

    // BOARDED or COULD_NOT_BOARD ("Boarded" and "Couldn'tBoard" are accepted too).
    [Required(ErrorMessage = "Say whether you boarded.")]
    public string? Outcome { get; set; }

    // CROWDED, DID_NOT_STOP or OTHER; required when you could not board.
    public string? Reason { get; set; }

    // Optional: LOW, MEDIUM or HIGH.
    public string? CrowdLevel { get; set; }
}

public record BoardingSessionView(string Id, string BusId, string BusName, string? RouteNumber, string StopId, string StopName, string Direction,
    string Towards, string Status, bool NotifyOnApproach, DateTime StartedAt, DateTime ExpiresAt, DateTime? CompletedAt, bool CanReport)
{
    public static BoardingSessionView From(BoardingSession s, BusViewModel? route, DateTime now, int graceMinutes)
    {
        var stops = route?.Stops.OrderBy(x => x.Order).ToList() ?? [];
        var stop = stops.FirstOrDefault(x => x.Id == s.BusStopId.ToString());
        var towards = stops.Count == 0 ? "" : s.Direction == TravelDirections.Return ? stops[0].Name : stops[^1].Name;
        var canReport = s.Status == BoardingSessionStatus.Waiting && now <= s.ExpiresAt.AddMinutes(graceMinutes);
        return new BoardingSessionView(s.Id.ToString(), s.BusId.ToString(), route?.BusName ?? "", route?.RouteNumber, s.BusStopId.ToString(),
            stop?.Name ?? "", s.Direction, towards, s.Status, s.NotifyOnApproach, s.StartedAt, s.ExpiresAt, s.CompletedAt, canReport);
    }
}

public record BoardingReportView(string Id, string SessionId, string Outcome, string? Reason, string? CrowdLevel, DateTime ReportedAt)
{
    public static BoardingReportView From(BoardingReport r) =>
        new(r.Id.ToString(), r.SessionId?.ToString() ?? "", r.Outcome, r.Reason, r.CrowdLevel, r.ReportedAt);
}

// One prediction, always with its confidence, sample size, mode and basis. Probability is a percentage (0-100) and
// null in observed_only mode. Basis says which reports it rests on: "this_hour" (same hour and day type),
// "nearby_hours" (an hour either side) or "all_times" (every hour and day at this stop).
public record BoardingPredictionView(string BusId, string StopId, double? Probability, string Confidence, int SampleSize, double EffectiveSampleSize,
    string Mode, string Basis, int Hour, string DayType, int ObservedBoarded, int ObservedFailed, DateTime? LastReportAt, DateTime? LastUpdated,
    string Message);

public record LiveEtaView(int Minutes, double DistanceKm, string Freshness, DateTime? LastUpdatedAt);

// Direction is the way this bus runs to head the same way as the commuter (FORWARD or RETURN along its own stops).
public record NextBusSuggestionView(string BusId, string BusName, string? RouteNumber, string StopId, string StopName, bool SameRoute,
    string Direction, LiveEtaView? Eta, BoardingPredictionView Prediction);

public record AlternativeStopSuggestionView(string StopId, string StopName, double Lat, double Lng, string Position, double WalkingKm,
    int WalkingMinutes, LiveEtaView? Eta, BoardingPredictionView Prediction);

public record BoardingSuggestionsView(string BusId, string StopId, string StopName, string Direction, string? NextStopName,
    List<NextBusSuggestionView> NextBuses, List<AlternativeStopSuggestionView> AlternativeStops, string Note);

public record HardTimeWindowView(string DayType, int StartHour, int EndHour, string Difficulty, double SuccessRate, string Confidence, int SampleSize);

public record HardTimesView(string BusId, string BusName, string? StopId, List<HardTimeWindowView> Windows, string Message);

public record SkipStopView(string StopId, string StopName, int DidNotStopReports, int TotalReports, double? SkipRate, List<int> TopHours);

public record SkipPatternsView(string BusId, string BusName, int DidNotStopReports, int TotalReports, List<SkipStopView> Stops, string Message);
