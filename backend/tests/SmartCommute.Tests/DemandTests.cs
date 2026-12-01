using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using SmartCommute.Server.Data;
using SmartCommute.Server.Models;
using SmartCommute.Server.Services;

namespace SmartCommute.Tests;

// Bus demand heatmap: filters in Dhaka time, demand levels, and forecasts that refuse to guess without history.
public class DemandRulesTests
{
    private static readonly DateTime Now = new(2026, 12, 1, 8, 30, 0, DateTimeKind.Utc); // 14:30 in Dhaka

    [Fact]
    public void Filters_are_checked_and_time_slots_use_Dhaka_hours()
    {
        Assert.NotNull(DemandFilter.Parse("weekend", "7d", null, Now).Error);
        Assert.NotNull(DemandFilter.Parse("all", "year", null, Now).Error);

        var (morning, _) = DemandFilter.Parse("morning", "7d", null, Now);
        Assert.Equal((6, 10), (morning!.HourFrom, morning.HourTo));
        Assert.Equal(Now.AddDays(-7), morning.FromUtc);

        // Today starts at midnight in Dhaka, which is 18:00 UTC the day before.
        var (today, _) = DemandFilter.Parse("all", "today", null, Now);
        Assert.Equal(new DateTime(2026, 11, 30, 18, 0, 0, DateTimeKind.Utc), today!.FromUtc);
        Assert.Null(today.HourFrom);

        // No date picked: every record counts.
        var (allDates, _) = DemandFilter.Parse("all", "all", null, Now);
        Assert.True(allDates!.FromUtc < Now.AddYears(-20));

        // "Current" is the last two hours, whatever the date range.
        var (current, _) = DemandFilter.Parse("current", "30d", null, Now);
        Assert.Equal(Now.AddHours(-2), current!.FromUtc);
    }

    [Theory]
    [InlineData(0, 40, "none")]
    [InlineData(40, 40, "very-high")]
    [InlineData(30, 40, "very-high")]
    [InlineData(20, 40, "high")]
    [InlineData(10, 40, "medium")]
    [InlineData(3, 40, "low")]
    public void Levels_compare_with_the_busiest_checkpoint(int score, int max, string level) =>
        Assert.Equal(level, DemandCalculationService.Level(score, max));

    [Theory]
    [InlineData("Merul", "merul", 0)]
    [InlineData("Rampura Bridge", "ramp", 1)]
    [InlineData("Khamar Bari Farmgate", "farmgate", 2)]
    [InlineData("Badda Link Road", "bad link", 3)]
    [InlineData("Merul", "Merul Badda", 4)]
    [InlineData("Mirpur 1", "Mirpur 10", null)]
    [InlineData("Gulshan 1", "Mohakhali", null)]
    public void Search_matches_whole_names_words_and_names_inside_the_text(string name, string query, int? score) =>
        Assert.Equal(score, DemandCalculationService.MatchScore(name, query));

    [Fact]
    public void Checkpoint_ids_ignore_case_and_spacing()
    {
        Assert.Equal(DemandCalculationService.CheckpointId("Merul Badda"), DemandCalculationService.CheckpointId("  merul  badda "));
    }

    private static DateTime Dhaka(int day, int hour) => new(2026, 11, day, hour, 0, 0, DateTimeKind.Unspecified);

    [Fact]
    public void A_forecast_is_the_average_of_the_same_hours_on_past_weeks()
    {
        // The next hour is Tuesday 1 Dec 14:00 Dhaka. The same hour on the 4 previous Tuesdays had 4, 6, 2 and 8 records.
        var from = new DateTime(2026, 12, 1, 14, 0, 0, DateTimeKind.Unspecified);
        var history = new Dictionary<DateTime, int> { [from.AddDays(-7)] = 4, [from.AddDays(-14)] = 6, [from.AddDays(-21)] = 2, [from.AddDays(-28)] = 8 };
        var w = DemandPredictionService.Forecast("1h", "Next 1 hour", from, 1, history, firstRecordDhaka: Dhaka(1, 0), totalRecords: 20);
        Assert.True(w.Sufficient);
        Assert.Equal(5, w.Expected);
        Assert.Equal(2, w.Low);
        Assert.Equal(8, w.High);
        Assert.Equal(4, w.WeeksUsed);
        Assert.Null(w.Message);
    }

    [Fact]
    public void Without_enough_history_there_is_no_forecast()
    {
        var from = new DateTime(2026, 12, 1, 14, 0, 0, DateTimeKind.Unspecified);
        // Records only since 20 Nov: just one earlier Tuesday is covered.
        var recent = DemandPredictionService.Forecast("1h", "Next 1 hour", from, 1, new() { [from.AddDays(-7)] = 9 }, Dhaka(20, 0), 50);
        Assert.False(recent.Sufficient);
        Assert.Null(recent.Expected);
        Assert.Equal(DemandPredictionService.Insufficient, recent.Message);
        // Long history but almost no records.
        var sparse = DemandPredictionService.Forecast("1h", "Next 1 hour", from, 1, new(), Dhaka(1, 0).AddMonths(-3), 3);
        Assert.False(sparse.Sufficient);
        // Nothing recorded at all.
        Assert.False(DemandPredictionService.Forecast("1h", "Next 1 hour", from, 1, new(), null, 0).Sufficient);
    }

    [Fact]
    public void Windows_start_at_the_current_Dhaka_hour_and_tomorrow_is_the_whole_next_day()
    {
        var windows = DemandPredictionService.Windows(Now);
        Assert.Equal(["1h", "3h", "6h", "tomorrow"], windows.Select(w => w.Key));
        Assert.Equal(new DateTime(2026, 12, 1, 14, 0, 0), windows[0].FromDhaka);
        Assert.Equal(new DateTime(2026, 12, 2, 0, 0, 0), windows[3].FromDhaka);
        Assert.Equal(24, windows[3].Hours);
    }
}

// End to end against PostgreSQL (skipped without SMARTCOMMUTE_TEST_DB): real bookings make demand, drivers only see
// their own route's insights, and no passenger is ever named.
[Collection(ServerCollection.Name)]
public class DemandFlowTests(TestServerFixture server)
{
    private void RequireServer() => Skip.If(server.Factory is null, server.SkipReason);

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    [SkippableFact]
    public async Task Bookings_make_demand_at_their_pickup_checkpoint_without_naming_anyone()
    {
        RequireServer();
        Guid routeId;
        string pickup;
        await using (var scope = server.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var seeded = db.Buses.Where(b => b.Stops.Count >= 2).OrderBy(b => b.RouteNumber).Select(b => new { b.Id, Stops = b.Stops.OrderBy(s => s.Order).ToList() }).First();
            routeId = seeded.Id;
            pickup = seeded.Stops[0].Name;
            var vehicle = new IndividualBus { BusId = seeded.Id, BusCode = $"DM-{Guid.NewGuid():N}"[..14], TotalPassengerCapacity = 40 };
            db.IndividualBuses.Add(vehicle);
            var (passenger, _) = await server.CreateUserAsync();
            foreach (var status in new[] { BookingStatus.Completed, BookingStatus.Cancelled })
            {
                db.BusBookings.Add(new BusBooking
                {
                    Code = $"SD-2026-{Guid.NewGuid():N}"[..14].ToUpperInvariant(), PassengerId = status == BookingStatus.Completed ? passenger.Id : (await server.CreateUserAsync()).User.Id,
                    IndividualBus = vehicle, BusId = seeded.Id, Status = status, PickupName = pickup, PickupLat = seeded.Stops[0].Lat, PickupLng = seeded.Stops[0].Lng, PickupOrder = seeded.Stops[0].Order,
                    DestinationName = seeded.Stops[1].Name, DestinationLat = seeded.Stops[1].Lat, DestinationLng = seeded.Stops[1].Lng, DestinationOrder = seeded.Stops[1].Order,
                    Fare = 10, DistanceKm = 1, CreatedAt = DateTime.UtcNow.AddMinutes(-30), ExpiresAt = DateTime.UtcNow.AddMinutes(30),
                });
            }
            await db.SaveChangesAsync();
        }
        var (_, viewer) = await server.CreateUserAsync();
        var map = (await JsonOf(await viewer.GetAsync("/api/demand/heatmap?time=all&range=today"))).GetProperty("data");
        var spot = map.GetProperty("checkpoints").EnumerateArray().First(c => c.GetProperty("id").GetString() == DemandCalculationService.CheckpointId(pickup));
        Assert.True(spot.GetProperty("requests").GetInt32() >= 2);
        Assert.True(spot.GetProperty("successful").GetInt32() >= 1);
        Assert.True(spot.GetProperty("cancelled").GetInt32() >= 1);
        Assert.NotEqual("none", spot.GetProperty("level").GetString());
        Assert.DoesNotContain("passengerId", map.ToString(), StringComparison.OrdinalIgnoreCase);

        var detail = await viewer.GetAsync($"/api/demand/checkpoints/{Uri.EscapeDataString(pickup)}?time=all&range=today");
        Assert.Equal(HttpStatusCode.OK, detail.StatusCode);
        var route = await viewer.GetAsync($"/api/demand/routes/{routeId}?time=all&range=today");
        Assert.True((await JsonOf(route)).GetProperty("data").GetProperty("requests").GetInt32() >= 2);

        Assert.Equal(HttpStatusCode.BadRequest, (await viewer.GetAsync("/api/demand/heatmap?time=weekend")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.ClientFor(null).GetAsync("/api/demand/heatmap")).StatusCode);
        var forecast = (await JsonOf(await viewer.GetAsync($"/api/demand/predictions?routeId={routeId}"))).GetProperty("data");
        Assert.Equal("Insufficient historical data for reliable demand prediction.", forecast.GetProperty("windows")[0].GetProperty("message").GetString());
    }
}
