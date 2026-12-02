using System.ComponentModel.DataAnnotations;

namespace SmartCommute.Server.Models;

// F20: Missed Boarding Assistant. A commuter waiting at a stop for a bus starts a boarding session, then says whether
// they got on. Those reports, aggregated per bus, stop, hour and day type, give an honest estimate of how likely it is
// to board there, and when someone could not, which other buses or nearby stops are better bets.
//
// In this project a Bus row is one route (there is no separate route table), and BusStop is a checkpoint on it, so a
// session names a BusId and a BusStopId of that bus. Nothing here duplicates Bus, BusStop or User.

public static class BoardingSessionStatus
{
    public const string Waiting = "WAITING";
    public const string Boarded = "BOARDED";
    public const string CouldNotBoard = "COULD_NOT_BOARD";
    public const string Expired = "EXPIRED";
    public const string Cancelled = "CANCELLED";

    public static readonly string[] All = [Waiting, Boarded, CouldNotBoard, Expired, Cancelled];
}

public static class BoardingOutcome
{
    public const string Boarded = "BOARDED";
    public const string CouldNotBoard = "COULD_NOT_BOARD";

    public static readonly string[] All = [Boarded, CouldNotBoard];
}

public static class BoardingFailureReason
{
    public const string Crowded = "CROWDED";
    public const string DidNotStop = "DID_NOT_STOP";
    public const string Other = "OTHER";

    public static readonly string[] All = [Crowded, DidNotStop, Other];
}

// How a day is bucketed for boarding statistics. In Bangladesh the working week is Sunday to Thursday, Friday is the
// weekly holiday and Saturday is a half-holiday for many offices, so the three behave differently on the roads.
// Public holidays (configured in Boarding:Holidays) count as HOLIDAY.
public static class BoardingDayType
{
    public const string Workday = "WORKDAY";
    public const string Friday = "FRIDAY";
    public const string Saturday = "SATURDAY";
    public const string Holiday = "HOLIDAY";

    public static readonly string[] All = [Workday, Friday, Saturday, Holiday];
}

// One wait for one bus at one stop. A user has at most one WAITING session at a time (enforced by a partial unique
// index). A session ends when its report is saved (BOARDED / COULD_NOT_BOARD), when the user cancels it, or when it
// passes ExpiresAt without a report (EXPIRED).
public class BoardingSession
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public User? User { get; set; }

    // The route (each Bus row is one route) and the stop on it where the commuter is waiting.
    public Guid BusId { get; set; }
    public Bus? Bus { get; set; }

    public Guid BusStopId { get; set; }
    public BusStop? BusStop { get; set; }

    // FORWARD: towards the route's last stop; RETURN: towards its first stop. Decides which live buses are coming.
    [MaxLength(10)]
    public string Direction { get; set; } = TravelDirections.Forward;

    [MaxLength(16)]
    public string Status { get; set; } = BoardingSessionStatus.Waiting;

    // The commuter may turn off the "your bus is close" alert for this wait.
    public bool NotifyOnApproach { get; set; } = true;

    // Set once the commuter has been told the bus is close, so they are told only once per session.
    public DateTime? ApproachNotifiedAt { get; set; }

    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public BoardingReport? Report { get; set; }

    // Optimistic concurrency: a report racing the expiry job (or a second tap) cannot both win.
    public uint Version { get; set; }
}

// What happened when the bus came: one per session (unique SessionId). Demo rows (IsDemo) have no session and are
// only written by the development seeder; statistics leave them out unless Boarding:IncludeDemoData is on.
// Reports flagged IsSuspicious are kept for review but never counted in statistics.
public class BoardingReport
{
    public Guid Id { get; set; }

    public Guid UserId { get; set; }
    public User? User { get; set; }

    public Guid? SessionId { get; set; }
    public BoardingSession? Session { get; set; }

    public Guid BusId { get; set; }
    public Bus? Bus { get; set; }

    public Guid BusStopId { get; set; }
    public BusStop? BusStop { get; set; }

    [MaxLength(10)]
    public string Direction { get; set; } = TravelDirections.Forward;

    [MaxLength(16)]
    public string Outcome { get; set; } = BoardingOutcome.Boarded;

    // Only for COULD_NOT_BOARD.
    [MaxLength(16)]
    public string? Reason { get; set; }

    // Optional, reusing the F19 crowd levels (LOW / MEDIUM / HIGH).
    [MaxLength(10)]
    public string? CrowdLevel { get; set; }

    // When the bus came, in UTC, and its Dhaka hour (0-23) and day type, worked out once when the report is saved
    // so statistics can group by them in SQL.
    public DateTime ReportedAt { get; set; } = DateTime.UtcNow;
    public int LocalHour { get; set; }

    [MaxLength(10)]
    public string DayType { get; set; } = BoardingDayType.Workday;

    public bool IsDemo { get; set; }

    public bool IsSuspicious { get; set; }

    [MaxLength(60)]
    public string? SuspiciousReason { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

// Aggregated reports for one bus, stop, Dhaka hour and day type. Written only by the statistics job (never from a
// request), so users can never change it directly. Counts are raw; the weighted figures apply time decay, so
// EffectiveSampleSize is the sum of the report weights and WeightedSuccessRate is the smoothed estimate.
public class StopBoardingStats
{
    public Guid Id { get; set; }

    public Guid BusId { get; set; }
    public Bus? Bus { get; set; }

    public Guid BusStopId { get; set; }
    public BusStop? BusStop { get; set; }

    public int Hour { get; set; }

    [MaxLength(10)]
    public string DayType { get; set; } = BoardingDayType.Workday;

    public int TotalReports { get; set; }
    public int SuccessfulBoardings { get; set; }
    public int FailedBoardings { get; set; }
    public int DidNotStopReports { get; set; }
    public int CrowdedReports { get; set; }

    public double WeightedSuccesses { get; set; }
    public double EffectiveSampleSize { get; set; }
    public double WeightedSuccessRate { get; set; }

    public DateTime? LastReportAt { get; set; }
    public DateTime LastUpdated { get; set; } = DateTime.UtcNow;
}
