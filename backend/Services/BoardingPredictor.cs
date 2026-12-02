using System.Globalization;
using SmartCommute.Server.Models;

namespace SmartCommute.Server.Services;

public static class BoardingConfidence
{
    public const string Low = "Low";
    public const string Medium = "Medium";
    public const string High = "High";
}

public static class BoardingPredictionMode
{
    // Enough weighted reports: a smoothed probability is shown.
    public const string Predicted = "predicted";

    // Too few: only the raw counts are shown, never a probability.
    public const string ObservedOnly = "observed_only";
}

// Weighted report counts for one group of reports (a bucket, or several buckets added together).
public readonly record struct BoardingTally(int Total, int Successful, double WeightedSuccesses, double WeightedTotal, DateTime? LastReportAt)
{
    public static readonly BoardingTally Empty = new(0, 0, 0, 0, null);

    public int Failed => Total - Successful;

    public static BoardingTally operator +(BoardingTally a, BoardingTally b) => new(
        a.Total + b.Total, a.Successful + b.Successful, a.WeightedSuccesses + b.WeightedSuccesses, a.WeightedTotal + b.WeightedTotal,
        a.LastReportAt is null ? b.LastReportAt : b.LastReportAt is null ? a.LastReportAt : a.LastReportAt > b.LastReportAt ? a.LastReportAt : b.LastReportAt);
}

// The honest answer for one tally: a probability only when the weighted sample allows it.
public record BoardingEstimate(double? Probability, string Confidence, string Mode, int SampleSize, double EffectiveSampleSize,
    int ObservedBoarded, int ObservedFailed, DateTime? LastReportAt);

// Phase 1 prediction engine: Bayesian (Beta prior) smoothing of time-decayed boarding reports. Pure functions, no
// database, so every rule here is unit-tested. It never invents a figure: below the minimum effective sample size
// the estimate has no probability and says observed_only.
public static class BoardingPredictor
{
    // The weight of a report this many days old: 1 today, halving every HalfLifeDays, 0 past MaxAgeDays.
    public static double Weight(double ageDays, BoardingOptions o)
    {
        if (ageDays > o.MaxAgeDays)
        {
            return 0;
        }
        var age = Math.Max(0, ageDays);
        return o.HalfLifeDays <= 0 ? 1 : Math.Pow(0.5, age / o.HalfLifeDays);
    }

    // (weighted successes + prior a) / (weighted total + prior a + prior b), between 0 and 1.
    public static double Smoothed(double weightedSuccesses, double weightedTotal, BoardingOptions o)
    {
        var a = Math.Max(0, o.PriorSuccesses);
        var b = Math.Max(0, o.PriorFailures);
        var denominator = weightedTotal + a + b;
        return denominator <= 0 ? 0 : Math.Clamp((weightedSuccesses + a) / denominator, 0, 1);
    }

    // Null below the minimum effective sample: no level of confidence justifies a probability then.
    public static string? ConfidenceFor(double effectiveSample, BoardingOptions o) =>
        effectiveSample < o.MinEffectiveSample ? null
        : effectiveSample < o.MediumConfidenceSample ? BoardingConfidence.Low
        : effectiveSample < o.HighConfidenceSample ? BoardingConfidence.Medium
        : BoardingConfidence.High;

    public static string Lower(string confidence) => confidence switch
    {
        BoardingConfidence.High => BoardingConfidence.Medium,
        _ => BoardingConfidence.Low,
    };

    public static BoardingEstimate Estimate(BoardingTally t, BoardingOptions o)
    {
        var effective = Math.Round(t.WeightedTotal, 2);
        var confidence = ConfidenceFor(t.WeightedTotal, o);
        if (confidence is null)
        {
            return new BoardingEstimate(null, BoardingConfidence.Low, BoardingPredictionMode.ObservedOnly, t.Total, effective, t.Successful, t.Failed, t.LastReportAt);
        }
        var percent = Math.Round(Smoothed(t.WeightedSuccesses, t.WeightedTotal, o) * 100, 1);
        return new BoardingEstimate(percent, confidence, BoardingPredictionMode.Predicted, t.Total, effective, t.Successful, t.Failed, t.LastReportAt);
    }

    // Adds reports to a tally, each weighted by its age at nowUtc.
    public static BoardingTally Tally(IEnumerable<(DateTime ReportedAt, bool Boarded)> reports, DateTime nowUtc, BoardingOptions o)
    {
        var tally = BoardingTally.Empty;
        foreach (var (at, boarded) in reports)
        {
            var w = Weight((nowUtc - at).TotalDays, o);
            if (w <= 0)
            {
                continue;
            }
            tally += new BoardingTally(1, boarded ? 1 : 0, boarded ? w : 0, w, at);
        }
        return tally;
    }

    // ---- Choosing which reports a prediction rests on ----

    public const string BasisThisHour = "this_hour";
    public const string BasisNearbyHours = "nearby_hours";
    public const string BasisAllTimes = "all_times";

    // Hours an hour apart, counting 23:00 and 00:00 as neighbours.
    public static bool NearHour(int hour, int target) => Math.Min(Math.Abs(hour - target), 24 - Math.Abs(hour - target)) <= 1;

    // The prediction for `hour` and `dayType` from one stop's buckets. It uses the most specific group with enough
    // weighted reports: the same hour and day type, then an hour either side, then every time at the stop (trusted
    // one confidence level less, since it mixes rush hour with quiet times). When none has enough, the estimate is
    // observed_only, with the raw counts of the most specific group that has any reports.
    public static (string Basis, BoardingEstimate Estimate) Choose(IEnumerable<(int Hour, string DayType, BoardingTally Tally)> buckets,
        int hour, string dayType, BoardingOptions o)
    {
        var rows = buckets.ToList();
        BoardingTally SumOf(Func<(int Hour, string DayType, BoardingTally Tally), bool> keep) =>
            rows.Where(keep).Aggregate(BoardingTally.Empty, (t, r) => t + r.Tally);
        var levels = new (string Basis, BoardingTally Tally)[]
        {
            (BasisThisHour, SumOf(r => r.Hour == hour && r.DayType == dayType)),
            (BasisNearbyHours, SumOf(r => NearHour(r.Hour, hour) && r.DayType == dayType)),
            (BasisAllTimes, SumOf(_ => true)),
        };
        foreach (var (basis, tally) in levels)
        {
            var estimate = Estimate(tally, o);
            if (estimate.Mode == BoardingPredictionMode.Predicted)
            {
                return (basis, basis == BasisAllTimes ? estimate with { Confidence = Lower(estimate.Confidence) } : estimate);
            }
        }
        var (observedBasis, observed) = levels.FirstOrDefault(l => l.Tally.Total > 0);
        return observedBasis is null ? (BasisAllTimes, Estimate(BoardingTally.Empty, o)) : (observedBasis, Estimate(observed, o));
    }

    // ---- Dhaka calendar ----

    public static int LocalHour(DateTime utc) => DhakaTime.FromUtc(utc).Hour;

    public static string DayTypeOf(DateTime utc, BoardingOptions o)
    {
        var local = DhakaTime.FromUtc(utc);
        var date = local.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        if (o.Holidays.Contains(date))
        {
            return BoardingDayType.Holiday;
        }
        return o.DayTypes.TryGetValue(local.DayOfWeek.ToString(), out var type) && BoardingDayType.All.Contains(type)
            ? type
            : BoardingDayType.Workday;
    }
}
