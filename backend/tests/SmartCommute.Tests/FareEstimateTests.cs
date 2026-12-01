using SmartCommute.Server.Services;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Tests;

// The fare estimate shown before and during a ride: distance along the route's stops times the route's per-km
// rate, rounded up, never below the route's minimum fare, and the same number ending the trip charges.
public class FareEstimateTests
{
    // Stops roughly 1.1 km apart going north along one line of longitude (0.01° latitude ≈ 1.11 km).
    private static BusViewModel Route(decimal minimum = 10, decimal perKm = 2.45m, bool bothWays = true) => new()
    {
        Id = Guid.NewGuid().ToString(),
        BusName = "Test Paribahan",
        BaseFare = minimum,
        PerKmFare = perKm,
        RunsBothWays = bothWays,
        Stops = new[] { "Gabtoli", "Technical", "Mirpur 1", "Mirpur 10", "Kalshi", "Airport", "Abdullahpur" }
            .Select((name, order) => new BusStopViewModel { Name = name, Order = order, Lat = 23.78 + order * 0.01, Lng = 90.36 })
            .ToList(),
    };

    [Fact]
    public void Short_ride_below_the_minimum_costs_the_minimum()
    {
        var (estimate, error) = TripService.EstimateFare(Route(), "Gabtoli", "Technical");
        Assert.Null(error);
        Assert.Equal(10m, estimate!.Fare); // 1.1 km × 2.45 = 2.7 → minimum 10
        Assert.True(estimate.MinimumApplied);
        Assert.Equal(1, estimate.Stops);
    }

    [Fact]
    public void Long_ride_is_charged_by_distance_rounded_up()
    {
        var route = Route();
        var (estimate, _) = TripService.EstimateFare(route, "Gabtoli", "Abdullahpur");
        var km = TripService.DistanceKm(route, 0, 6);
        Assert.Equal(Math.Ceiling(2.45m * (decimal)km), estimate!.Fare);
        Assert.False(estimate.MinimumApplied);
        Assert.InRange(estimate.DistanceKm, 6.5, 6.8);
    }

    [Fact]
    public void Estimate_matches_the_fare_charged_at_the_end_of_the_trip()
    {
        var route = Route(minimum: 5, perKm: 3);
        var (estimate, _) = TripService.EstimateFare(route, "Technical", "Airport");
        Assert.Equal(TripService.Fare(route, TripService.DistanceKm(route, 1, 5)), estimate!.Fare);
    }

    [Fact]
    public void Stop_names_ignore_case_and_spacing_and_return_the_route_spelling()
    {
        var (estimate, _) = TripService.EstimateFare(Route(), "  mirpur 1 ", "KALSHI");
        Assert.Equal("Mirpur 1", estimate!.Source);
        Assert.Equal("Kalshi", estimate.Destination);
    }

    [Fact]
    public void Same_stop_is_refused()
    {
        var (estimate, error) = TripService.EstimateFare(Route(), "Kalshi", "Kalshi");
        Assert.Null(estimate);
        Assert.NotNull(error);
    }

    [Theory]
    [InlineData("Motijheel", "Kalshi")]
    [InlineData("Kalshi", "Motijheel")]
    public void Stop_not_on_the_route_is_refused(string from, string to)
    {
        var (estimate, error) = TripService.EstimateFare(Route(), from, to);
        Assert.Null(estimate);
        Assert.Contains("Motijheel", error);
    }

    [Fact]
    public void Missing_stop_is_refused()
    {
        Assert.NotNull(TripService.EstimateFare(Route(), "Kalshi", "").Error);
    }

    [Fact]
    public void Return_ride_costs_the_same_as_the_ride_out()
    {
        var route = Route();
        Assert.Equal(TripService.EstimateFare(route, "Gabtoli", "Kalshi").Estimate!.Fare,
            TripService.EstimateFare(route, "Kalshi", "Gabtoli").Estimate!.Fare);
    }

    [Fact]
    public void One_way_route_refuses_riding_backwards()
    {
        var (estimate, error) = TripService.EstimateFare(Route(bothWays: false), "Kalshi", "Gabtoli");
        Assert.Null(estimate);
        Assert.Contains("one way", error);
    }

    [Fact]
    public void Rates_come_from_the_route_not_a_fixed_number()
    {
        var cheap = TripService.EstimateFare(Route(minimum: 10, perKm: 2), "Gabtoli", "Abdullahpur").Estimate!;
        var dear = TripService.EstimateFare(Route(minimum: 10, perKm: 4), "Gabtoli", "Abdullahpur").Estimate!;
        Assert.True(dear.Fare > cheap.Fare);
        Assert.Equal(4m, dear.PerKmFare);
    }
}
