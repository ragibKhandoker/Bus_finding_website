using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Services;

// Demand forecasts from history, with a simple, explainable method (a seasonal average):
//   the expected demand in a coming window = the average of the demand in the same Dhaka hours on the same weekday
//   over the past weeks (up to 8), counting only weeks the records already cover. Low/High are the smallest and
//   largest of those weeks. No accuracy or confidence is claimed.
// With fewer than MinWeeks covered weeks, or too few records in the period, the window says so instead of guessing.
public class DemandPredictionService(DemandCalculationService demand)
{
    public const int WeeksBack = 8;
    public const int MinWeeks = 3;
    public const int MinRecords = 10;
    public const string Insufficient = "Insufficient historical data for reliable demand prediction.";
    public const string Method = "Average of the same weekday and hours over the past weeks (up to 8), from real bookings and boardings.";

    // The windows: the next 1, 3 and 6 hours (from the start of the current Dhaka hour) and the whole of tomorrow.
    public static List<(string Key, string Label, DateTime FromDhaka, int Hours)> Windows(DateTime nowUtc)
    {
        var now = DemandCalculationService.ToDhaka(nowUtc);
        var hour = new DateTime(now.Year, now.Month, now.Day, now.Hour, 0, 0, DateTimeKind.Unspecified);
        return
        [
            ("1h", "Next 1 hour", hour, 1),
            ("3h", "Next 3 hours", hour, 3),
            ("6h", "Next 6 hours", hour, 6),
            ("tomorrow", "Tomorrow", now.Date.AddDays(1), 24),
        ];
    }

    // The forecast for one window from hourly history (Dhaka local hour → count) and the first record's Dhaka time.
    public static PredictionWindowView Forecast(string key, string label, DateTime fromDhaka, int hours, Dictionary<DateTime, int> history,
        DateTime? firstRecordDhaka, int totalRecords)
    {
        var fromUtc = DemandCalculationService.ToUtc(fromDhaka);
        var toUtc = fromUtc.AddHours(hours);
        if (firstRecordDhaka is null || totalRecords < MinRecords)
        {
            return new PredictionWindowView(key, label, fromUtc, toUtc, false, null, null, null, 0, Insufficient);
        }
        var weeks = new List<int>();
        for (var k = 1; k <= WeeksBack; k++)
        {
            var start = fromDhaka.AddDays(-7 * k);
            if (start < firstRecordDhaka.Value)
            {
                break; // older weeks are not covered by any record, so they would count as zero wrongly
            }
            var sum = 0;
            for (var h = 0; h < hours; h++)
            {
                sum += history.GetValueOrDefault(start.AddHours(h));
            }
            weeks.Add(sum);
        }
        if (weeks.Count < MinWeeks)
        {
            return new PredictionWindowView(key, label, fromUtc, toUtc, false, null, null, null, weeks.Count, Insufficient);
        }
        return new PredictionWindowView(key, label, fromUtc, toUtc, true, Math.Round(weeks.Average(), 1), weeks.Min(), weeks.Max(), weeks.Count, null);
    }

    // Forecasts for all of Dhaka, one route, or one checkpoint.
    public async Task<PredictionView> PredictAsync(Guid? routeId, string? checkpointId, string? scopeName, DateTime nowUtc, CancellationToken ct)
    {
        var history = await demand.HourlyHistoryAsync(routeId, checkpointId, 7 * WeeksBack + 2, nowUtc, ct);
        var first = await demand.FirstRecordAsync(ct);
        var firstDhaka = first is { } f ? DemandCalculationService.ToDhaka(f) : (DateTime?)null;
        var total = history.Values.Sum();
        var windows = Windows(nowUtc).Select(w => Forecast(w.Key, w.Label, w.FromDhaka, w.Hours, history, firstDhaka, total)).ToList();
        var scope = checkpointId is not null ? "checkpoint" : routeId is not null ? "route" : "dhaka";
        return new PredictionView(scope, scopeName, Method, windows, DateTime.UtcNow);
    }
}
