using SmartCommute.Server.Models;
using SmartCommute.Server.Services;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Tests;

// On-demand pickup: route matching (the bus never leaves its route) and the booking/payment lifecycle.
public class BookingRouteMatcherTests
{
    // Merul Badda → Rampura → Malibagh → Farmgate, about 1.5–3 km apart (real Dhaka coordinates).
    private static readonly (string Name, double Lat, double Lng)[] Points =
    [
        ("Merul Badda", 23.7720, 90.4255), ("Rampura", 23.7612, 90.4207), ("Malibagh", 23.7490, 90.4135), ("Farmgate", 23.7575, 90.3897),
    ];

    private static BusViewModel Route(bool bothWays = true) => new()
    {
        Id = Guid.NewGuid().ToString(), BusName = "Test Paribahan", BaseFare = 10, PerKmFare = 2.45m, RunsBothWays = bothWays,
        Stops = Points.Select((p, i) => new BusStopViewModel { Id = Guid.NewGuid().ToString(), Name = p.Name, Lat = p.Lat, Lng = p.Lng, Order = i + 1 }).ToList(),
    };

    private static BookingCheckpoint At(string name, double dLat = 0, double dLng = 0)
    {
        var p = Points.First(x => x.Name == name);
        return new BookingCheckpoint(name, p.Lat + dLat, p.Lng + dLng);
    }

    [Fact]
    public void Pickup_then_destination_along_the_route_is_eligible()
    {
        var (leg, error) = BookingRouteMatcher.Match(Route(), At("Rampura"), At("Farmgate"), 400);
        Assert.Null(error);
        Assert.Equal(1, leg!.PickupIndex);
        Assert.Equal(3, leg.DestinationIndex);
        Assert.Equal(DriverTripDirection.Forward, leg.Direction);
        Assert.InRange(leg.DistanceKm, 3.5, 5);
    }

    [Fact]
    public void A_place_the_route_does_not_pass_is_not_eligible()
    {
        var mirpur = new BookingCheckpoint("Mirpur 10", 23.8069, 90.3687);
        var (leg, error) = BookingRouteMatcher.Match(Route(), mirpur, At("Farmgate"), 400);
        Assert.Null(leg);
        Assert.Contains("does not stop at Mirpur 10", error);
    }

    [Fact]
    public void A_stop_with_the_same_name_somewhere_else_is_not_a_match()
    {
        // "Rampura" typed in, but 3 km away from the route's Rampura: never matched by name alone.
        var (leg, _) = BookingRouteMatcher.Match(Route(), At("Rampura", 0.03), At("Farmgate"), 400);
        Assert.Null(leg);
    }

    [Fact]
    public void A_checkpoint_a_little_off_the_stop_still_matches_within_the_tolerance()
    {
        Assert.NotNull(BookingRouteMatcher.Match(Route(), At("Rampura", 0.002), At("Farmgate"), 400).Leg); // ~220 m
        Assert.Null(BookingRouteMatcher.Match(Route(), At("Rampura", 0.002), At("Farmgate"), 100).Leg);
    }

    [Fact]
    public void The_return_direction_needs_a_route_that_runs_both_ways()
    {
        var (back, _) = BookingRouteMatcher.Match(Route(bothWays: true), At("Farmgate"), At("Rampura"), 400);
        Assert.Equal(DriverTripDirection.Return, back!.Direction);
        var (oneWay, error) = BookingRouteMatcher.Match(Route(bothWays: false), At("Farmgate"), At("Rampura"), 400);
        Assert.Null(oneWay);
        Assert.Contains("one way", error);
    }

    [Fact]
    public void The_same_stop_for_both_ends_is_refused()
    {
        Assert.Contains("same stop", BookingRouteMatcher.Match(Route(), At("Malibagh"), At("Malibagh"), 400).Error);
    }

    [Fact]
    public void A_live_bus_before_the_pickup_is_coming_and_one_past_it_is_not()
    {
        var stops = BookingRouteMatcher.Ordered(Route());
        // At Merul Badda, heading forward to Rampura (index 1): about 1.3 km to go.
        var coming = BookingRouteMatcher.KmToPickup(stops, DriverTripDirection.Forward, 1, 23.7720, 90.4255);
        Assert.InRange(coming!.Value, 1.0, 1.6);
        // At Malibagh, already past Rampura.
        var passed = BookingRouteMatcher.KmToPickup(stops, DriverTripDirection.Forward, 1, 23.7490, 90.4135);
        Assert.True(passed < -BookingRouteMatcher.PassedKm);
        // Coming back the other way from Farmgate, Rampura is still ahead.
        var returning = BookingRouteMatcher.KmToPickup(stops, DriverTripDirection.Return, 1, 23.7575, 90.3897);
        Assert.True(returning > 2);
    }

    [Fact]
    public void Arrival_time_uses_the_live_speed_when_moving_else_the_average()
    {
        Assert.Equal(6, BookingRouteMatcher.EtaMinutes(2, 20, 25));
        Assert.Equal(5, BookingRouteMatcher.EtaMinutes(2, 0, 25)); // standing still: the bus's usual average speed
        Assert.Null(BookingRouteMatcher.EtaMinutes(null, 20, 25));
    }
}

public class BookingRulesTests
{
    private static BusBooking With(string status, string payment = BookingPaymentStatus.Pending) =>
        new() { Status = status, PaymentStatus = payment, Code = "SD-2026-ABCDEF" };

    [Fact]
    public void Boarding_needs_an_accepted_booking_and_happens_once()
    {
        Assert.Null(BookingRules.CanBoard(With(BookingStatus.Accepted)));
        Assert.Contains("Accept", BookingRules.CanBoard(With(BookingStatus.Pending)));
        Assert.Contains("already confirmed", BookingRules.CanBoard(With(BookingStatus.Boarded)));
        Assert.NotNull(BookingRules.CanBoard(With(BookingStatus.Cancelled)));
    }

    [Fact]
    public void Payment_is_separate_from_boarding_and_confirmed_once()
    {
        Assert.Contains("boarding first", BookingRules.CanConfirmPayment(With(BookingStatus.Accepted)));
        Assert.Null(BookingRules.CanConfirmPayment(With(BookingStatus.Boarded)));   // on the bus, fare still PENDING
        Assert.Null(BookingRules.CanConfirmPayment(With(BookingStatus.Completed))); // paid at the door
        Assert.Contains("already marked as paid", BookingRules.CanConfirmPayment(With(BookingStatus.Boarded, BookingPaymentStatus.Paid)));
    }

    [Fact]
    public void A_journey_completes_only_after_boarding()
    {
        Assert.Null(BookingRules.CanComplete(With(BookingStatus.Boarded)));
        Assert.Contains("not boarded", BookingRules.CanComplete(With(BookingStatus.Accepted)));
        Assert.Contains("already completed", BookingRules.CanComplete(With(BookingStatus.Completed)));
    }

    [Theory]
    [InlineData(BookingStatus.Pending, true)]
    [InlineData(BookingStatus.Accepted, true)]
    [InlineData(BookingStatus.Boarded, false)]
    [InlineData(BookingStatus.Completed, false)]
    [InlineData(BookingStatus.Rejected, false)]
    public void Passengers_cancel_only_before_boarding(string status, bool allowed) =>
        Assert.Equal(allowed, BookingRules.CanCancelByPassenger(With(status)) is null);

    [Fact]
    public void Only_a_pending_request_can_be_answered_and_only_an_accepted_pickup_called_off()
    {
        Assert.Null(BookingRules.CanAnswer(With(BookingStatus.Pending)));
        Assert.NotNull(BookingRules.CanAnswer(With(BookingStatus.Accepted)));
        Assert.Null(BookingRules.CanCancelPickup(With(BookingStatus.Accepted)));
        Assert.NotNull(BookingRules.CanCancelPickup(With(BookingStatus.Boarded)));
    }

    [Fact]
    public void Free_seats_count_both_passengers_on_board_and_reserved_pickups()
    {
        Assert.Equal(3, BookingRules.FreeSeats(new IndividualBus { TotalPassengerCapacity = 10, CurrentPassengerCount = 5, ReservedSeats = 2 }));
        Assert.Equal(0, BookingRules.FreeSeats(new IndividualBus { TotalPassengerCapacity = 10, CurrentPassengerCount = 9, ReservedSeats = 3 }));
    }

    [Fact]
    public void Booking_ids_are_short_readable_and_typed_in_any_way()
    {
        var code = BookingRules.NewCode(new DateTime(2026, 12, 1, 6, 0, 0, DateTimeKind.Utc));
        Assert.Matches("^SD-2026-[2-9A-HJ-NP-Z]{6}$", code);
        Assert.Equal("SD-2026-4K7Q2M", BookingRules.NormalizeCode(" sd 2026 4k7q2m "));
        Assert.Equal("SD-2026-4K7Q2M", BookingRules.NormalizeCode("sd-2026-4k7q2m"));
        Assert.NotEqual(BookingRules.NewCode(DateTime.UtcNow), BookingRules.NewCode(DateTime.UtcNow));
    }
}
