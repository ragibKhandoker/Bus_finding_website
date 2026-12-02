using SmartCommute.Server.Models;
using SmartCommute.Server.Services;

namespace SmartCommute.Tests;

// F20 Phase 1 prediction engine: Bayesian smoothing of time-decayed reports, the minimum-sample rule, confidence
// levels, the fallback from this hour to nearby hours to all times, and the Dhaka calendar. Pure functions, no database.
public class BoardingPredictorTests
{
    private static BoardingOptions Options() => new()
    {
        PriorSuccesses = 1, PriorFailures = 1, HalfLifeDays = 14, MaxAgeDays = 120,
        MinEffectiveSample = 10, MediumConfidenceSample = 20, HighConfidenceSample = 50,
    };

    private static readonly DateTime Now = new(2026, 12, 2, 4, 0, 0, DateTimeKind.Utc); // Wednesday 10:00 in Dhaka

    // n reports of the given age, `boarded` of them successful.
    private static IEnumerable<(DateTime, bool)> Reports(int n, int boarded, double ageDays) =>
        Enumerable.Range(0, n).Select(i => (Now.AddDays(-ageDays), i < boarded));

    // A tally of fresh (weight 1) reports.
    private static BoardingTally Fresh(int total, int boarded) => BoardingPredictor.Tally(Reports(total, boarded, 0), Now, Options());

    // ---- Time decay ----

    [Fact]
    public void A_report_from_today_has_full_weight()
    {
        Assert.Equal(1, BoardingPredictor.Weight(0, Options()), 6);
    }

    [Fact]
    public void A_report_loses_half_its_weight_every_half_life()
    {
        var o = Options();
        Assert.Equal(0.5, BoardingPredictor.Weight(14, o), 6);
        Assert.Equal(0.25, BoardingPredictor.Weight(28, o), 6);
    }

    [Fact]
    public void Recent_reports_weigh_more_than_older_ones()
    {
        var o = Options();
        Assert.True(BoardingPredictor.Weight(0, o) > BoardingPredictor.Weight(3, o));
        Assert.True(BoardingPredictor.Weight(3, o) > BoardingPredictor.Weight(7, o));
        Assert.True(BoardingPredictor.Weight(7, o) > BoardingPredictor.Weight(60, o));
    }

    [Fact]
    public void Reports_older_than_the_maximum_age_are_excluded()
    {
        var o = Options();
        Assert.Equal(0, BoardingPredictor.Weight(121, o));
        var tally = BoardingPredictor.Tally(Reports(30, 30, 121).Concat(Reports(2, 1, 1)), Now, o);
        Assert.Equal(2, tally.Total);
        Assert.Equal(1, tally.Successful);
    }

    [Fact]
    public void A_report_dated_in_the_future_is_not_weighted_above_one()
    {
        Assert.Equal(1, BoardingPredictor.Weight(-2, Options()), 6);
    }

    [Fact]
    public void Recent_failures_pull_the_estimate_down_more_than_old_ones()
    {
        var o = Options();
        // Same counts (20 boarded, 20 failed); only which ones are recent differs.
        var failuresRecent = BoardingPredictor.Tally(Reports(20, 0, 0).Concat(Reports(20, 20, 45)), Now, o);
        var failuresOld = BoardingPredictor.Tally(Reports(20, 0, 45).Concat(Reports(20, 20, 0)), Now, o);
        var recent = BoardingPredictor.Estimate(failuresRecent, o);
        var old = BoardingPredictor.Estimate(failuresOld, o);
        Assert.Equal(40, recent.SampleSize);
        Assert.Equal(40, old.SampleSize);
        Assert.True(recent.Probability < 30, $"recent failures: {recent.Probability}");
        Assert.True(old.Probability > 70, $"old failures: {old.Probability}");
    }

    // ---- Bayesian smoothing ----

    [Fact]
    public void Smoothing_adds_the_prior_to_the_weighted_counts()
    {
        // (8 + 1) / (10 + 1 + 1) = 0.75
        Assert.Equal(0.75, BoardingPredictor.Smoothed(8, 10, Options()), 6);
    }

    [Fact]
    public void Smoothing_with_no_reports_is_the_prior_mean()
    {
        Assert.Equal(0.5, BoardingPredictor.Smoothed(0, 0, Options()), 6);
    }

    [Fact]
    public void Smoothing_keeps_a_perfect_record_below_certainty()
    {
        var p = BoardingPredictor.Smoothed(12, 12, Options());
        Assert.True(p < 1);
        Assert.Equal(13.0 / 14.0, p, 6);
    }

    // ---- Minimum sample and low-data fallback ----

    [Fact]
    public void Below_the_minimum_effective_sample_no_probability_is_given()
    {
        var e = BoardingPredictor.Estimate(Fresh(9, 6), Options());
        Assert.Null(e.Probability);
        Assert.Equal(BoardingPredictionMode.ObservedOnly, e.Mode);
        Assert.Equal(BoardingConfidence.Low, e.Confidence);
        Assert.Equal(6, e.ObservedBoarded);
        Assert.Equal(3, e.ObservedFailed);
        Assert.Equal(9, e.SampleSize);
    }

    [Fact]
    public void The_threshold_counts_weighted_reports_not_raw_ones()
    {
        // 15 reports, each about 30 days old: weight 0.5^(30/14) ≈ 0.23, so about 3.4 effective reports.
        var o = Options();
        var e = BoardingPredictor.Estimate(BoardingPredictor.Tally(Reports(15, 10, 30), Now, o), o);
        Assert.Equal(15, e.SampleSize);
        Assert.True(e.EffectiveSampleSize < 10);
        Assert.Null(e.Probability);
        Assert.Equal(BoardingPredictionMode.ObservedOnly, e.Mode);
    }

    [Fact]
    public void With_no_reports_the_estimate_is_empty_not_invented()
    {
        var e = BoardingPredictor.Estimate(BoardingTally.Empty, Options());
        Assert.Null(e.Probability);
        Assert.Equal(0, e.SampleSize);
        Assert.Null(e.LastReportAt);
    }

    // ---- Confidence ----

    [Theory]
    [InlineData(10, "Low")]
    [InlineData(19, "Low")]
    [InlineData(20, "Medium")]
    [InlineData(49, "Medium")]
    [InlineData(50, "High")]
    [InlineData(200, "High")]
    public void Confidence_follows_the_weighted_sample_size(int reports, string expected)
    {
        var e = BoardingPredictor.Estimate(Fresh(reports, reports / 2), Options());
        Assert.Equal(BoardingPredictionMode.Predicted, e.Mode);
        Assert.NotNull(e.Probability);
        Assert.Equal(expected, e.Confidence);
    }

    [Fact]
    public void Thresholds_come_from_configuration()
    {
        var o = Options();
        o.MinEffectiveSample = 3;
        o.MediumConfidenceSample = 5;
        o.HighConfidenceSample = 8;
        Assert.Equal(BoardingConfidence.Low, BoardingPredictor.Estimate(Fresh(3, 2), o).Confidence);
        Assert.Equal(BoardingConfidence.High, BoardingPredictor.Estimate(Fresh(8, 2), o).Confidence);
    }

    [Fact]
    public void Probability_is_a_rounded_percentage()
    {
        // (36 + 1) / (45 + 2) = 78.72 %
        var e = BoardingPredictor.Estimate(Fresh(45, 36), Options());
        Assert.Equal(78.7, e.Probability);
        Assert.Equal(BoardingConfidence.Medium, e.Confidence);
    }

    // ---- Which reports a prediction rests on ----

    private static (int, string, BoardingTally) Bucket(int hour, string dayType, int total, int boarded) => (hour, dayType, Fresh(total, boarded));

    [Fact]
    public void The_same_hour_and_day_type_is_used_when_it_has_enough_reports()
    {
        var (basis, e) = BoardingPredictor.Choose(
            [Bucket(8, BoardingDayType.Workday, 30, 9), Bucket(11, BoardingDayType.Workday, 30, 27)], 8, BoardingDayType.Workday, Options());
        Assert.Equal(BoardingPredictor.BasisThisHour, basis);
        Assert.Equal(30, e.SampleSize);
        Assert.True(e.Probability < 40, "rush hour is hard to board");
    }

    [Fact]
    public void A_thin_hour_falls_back_to_the_hours_either_side()
    {
        var (basis, e) = BoardingPredictor.Choose(
            [Bucket(8, BoardingDayType.Workday, 4, 1), Bucket(7, BoardingDayType.Workday, 5, 2), Bucket(9, BoardingDayType.Workday, 6, 2)],
            8, BoardingDayType.Workday, Options());
        Assert.Equal(BoardingPredictor.BasisNearbyHours, basis);
        Assert.Equal(15, e.SampleSize);
        Assert.Equal(BoardingPredictionMode.Predicted, e.Mode);
    }

    [Fact]
    public void Other_day_types_are_not_mixed_into_this_hour()
    {
        var (basis, _) = BoardingPredictor.Choose(
            [Bucket(8, BoardingDayType.Friday, 40, 38), Bucket(14, BoardingDayType.Workday, 1, 0)], 8, BoardingDayType.Workday, Options());
        Assert.Equal(BoardingPredictor.BasisAllTimes, basis);
    }

    [Fact]
    public void All_times_is_the_last_resort_and_is_trusted_one_level_less()
    {
        // 25 reports spread over the day: Medium by size, reported as Low because it mixes all hours.
        var (basis, e) = BoardingPredictor.Choose(
            [Bucket(6, BoardingDayType.Workday, 5, 4), Bucket(13, BoardingDayType.Workday, 8, 6), Bucket(19, BoardingDayType.Friday, 12, 9)],
            8, BoardingDayType.Workday, Options());
        Assert.Equal(BoardingPredictor.BasisAllTimes, basis);
        Assert.Equal(BoardingConfidence.Low, e.Confidence);
        Assert.Equal(25, e.SampleSize);
    }

    [Fact]
    public void Without_enough_reports_anywhere_the_most_specific_counts_are_shown()
    {
        var (basis, e) = BoardingPredictor.Choose(
            [Bucket(8, BoardingDayType.Workday, 3, 2), Bucket(15, BoardingDayType.Workday, 2, 1)], 8, BoardingDayType.Workday, Options());
        Assert.Equal(BoardingPredictor.BasisThisHour, basis);
        Assert.Equal(BoardingPredictionMode.ObservedOnly, e.Mode);
        Assert.Null(e.Probability);
        Assert.Equal(2, e.ObservedBoarded);
        Assert.Equal(1, e.ObservedFailed);
    }

    [Fact]
    public void A_stop_with_no_reports_gives_an_empty_observed_only_estimate()
    {
        var (basis, e) = BoardingPredictor.Choose([], 8, BoardingDayType.Workday, Options());
        Assert.Equal(BoardingPredictor.BasisAllTimes, basis);
        Assert.Equal(BoardingPredictionMode.ObservedOnly, e.Mode);
        Assert.Equal(0, e.SampleSize);
    }

    [Theory]
    [InlineData(23, 0, true)]
    [InlineData(0, 23, true)]
    [InlineData(8, 9, true)]
    [InlineData(8, 10, false)]
    public void Nearby_hours_wrap_around_midnight(int hour, int target, bool near)
    {
        Assert.Equal(near, BoardingPredictor.NearHour(hour, target));
    }

    // ---- Dhaka calendar ----

    [Fact]
    public void Hours_are_Dhaka_local_time()
    {
        Assert.Equal(8, BoardingPredictor.LocalHour(new DateTime(2026, 12, 2, 2, 0, 0, DateTimeKind.Utc)));
    }

    [Theory]
    [InlineData(2026, 12, 6, 4, "WORKDAY")]   // Sunday
    [InlineData(2026, 12, 10, 4, "WORKDAY")]  // Thursday
    [InlineData(2026, 12, 11, 4, "FRIDAY")]
    [InlineData(2026, 12, 12, 4, "SATURDAY")]
    [InlineData(2026, 12, 10, 20, "FRIDAY")]  // Thursday 20:00 UTC is Friday 02:00 in Dhaka
    public void Day_types_follow_the_Bangladesh_week(int y, int m, int d, int utcHour, string expected)
    {
        Assert.Equal(expected, BoardingPredictor.DayTypeOf(new DateTime(y, m, d, utcHour, 0, 0, DateTimeKind.Utc), Options()));
    }

    [Fact]
    public void Configured_public_holidays_are_holidays()
    {
        var o = Options();
        o.Holidays = ["2026-12-16"]; // Victory Day, a Wednesday
        Assert.Equal(BoardingDayType.Holiday, BoardingPredictor.DayTypeOf(new DateTime(2026, 12, 16, 4, 0, 0, DateTimeKind.Utc), o));
    }

    [Fact]
    public void The_day_type_mapping_is_configurable()
    {
        var o = Options();
        o.DayTypes["Saturday"] = "WORKDAY";
        Assert.Equal(BoardingDayType.Workday, BoardingPredictor.DayTypeOf(new DateTime(2026, 12, 12, 4, 0, 0, DateTimeKind.Utc), o));
    }

    // ---- Request parsing ----

    [Theory]
    [InlineData("Boarded", "BOARDED")]
    [InlineData("BOARDED", "BOARDED")]
    [InlineData("Couldn'tBoard", "COULD_NOT_BOARD")]
    [InlineData("COULD_NOT_BOARD", "COULD_NOT_BOARD")]
    [InlineData("could not board", "COULD_NOT_BOARD")]
    [InlineData("maybe", null)]
    [InlineData(null, null)]
    public void Outcomes_accept_the_documented_spellings(string? input, string? expected)
    {
        Assert.Equal(expected, BoardingService.NormalizeOutcome(input));
    }

    [Theory]
    [InlineData("Crowded", "CROWDED")]
    [InlineData("Too Crowded", "CROWDED")]
    [InlineData("DidNotStop", "DID_NOT_STOP")]
    [InlineData("Bus Didn't Stop", "DID_NOT_STOP")]
    [InlineData("other", "OTHER")]
    [InlineData("late", null)]
    public void Reasons_accept_the_documented_spellings(string input, string? expected)
    {
        Assert.Equal(expected, BoardingService.NormalizeReason(input));
    }

    // ---- "Your bus is almost here" ----

    [Theory]
    [InlineData(0.5, 6, true)]     // within 800 m
    [InlineData(0.8, 10, true)]    // exactly 800 m
    [InlineData(2.0, 3, true)]     // far, but 3 minutes away (fast road)
    [InlineData(2.0, 8, false)]    // far and 8 minutes away
    [InlineData(0.0, 0, true)]     // at the stop
    [InlineData(-0.1, null, true)] // just reaching it
    [InlineData(-0.5, null, false)] // already passed
    public void The_approach_alert_uses_distance_or_time(double km, int? eta, bool alert)
    {
        Assert.Equal(alert, BoardingService.IsApproaching(km, eta, new BoardingOptions { ApproachMeters = 800, ApproachMinutes = 4 }));
    }

    [Fact]
    public void No_alert_when_the_bus_cannot_be_placed_on_the_route()
    {
        Assert.False(BoardingService.IsApproaching(null, 1, new BoardingOptions()));
    }

    [Fact]
    public void Difficulty_levels_follow_the_success_rate()
    {
        Assert.Equal("High", BoardingInsightsService.Difficulty(0.35));
        Assert.Equal("Medium", BoardingInsightsService.Difficulty(0.6));
        Assert.Equal("Low", BoardingInsightsService.Difficulty(0.85));
    }
}
