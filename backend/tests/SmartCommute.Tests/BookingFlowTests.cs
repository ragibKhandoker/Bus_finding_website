using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartCommute.Server.Data;
using SmartCommute.Server.Models;
using SmartCommute.Server.Services;

namespace SmartCommute.Tests;

// On-demand bus pickup end to end against PostgreSQL (skipped without SMARTCOMMUTE_TEST_DB): passenger books,
// the bus crew accepts, verifies the Booking ID, confirms boarding, cash and drop-off; plus every safety rule.
[Collection(ServerCollection.Name)]
public class BookingFlowTests(TestServerFixture server)
{
    private void RequireServer() => Skip.If(server.Factory is null, server.SkipReason);

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    // A route of its own (Merul Badda → Rampura → Malibagh → Farmgate, a few hundred metres off the real stops so
    // no seeded route matches), one vehicle with the given seats, and an approved driver assigned to it.
    private async Task<(Guid VehicleId, HttpClient Crew, Guid CrewId)> BusWithCrewAsync(int seats)
    {
        await using var scope = server.Scope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tokens = scope.ServiceProvider.GetRequiredService<JwtTokenService>();
        var id = Guid.NewGuid().ToString("N");
        var bus = new Bus
        {
            BusName = $"Pickup Test {id[..6]}", RouteNumber = $"PT-{id[..4]}", BaseFare = 10, PerKmFare = 2.45m, RunsBothWays = false,
            Stops =
            [
                new BusStop { Name = "Merul Badda", Lat = 23.7720 + 0.01, Lng = 90.4255, Order = 1 },
                new BusStop { Name = "Rampura", Lat = 23.7612 + 0.01, Lng = 90.4207, Order = 2 },
                new BusStop { Name = "Malibagh", Lat = 23.7490 + 0.01, Lng = 90.4135, Order = 3 },
                new BusStop { Name = "Farmgate", Lat = 23.7575 + 0.01, Lng = 90.3897, Order = 4 },
            ],
        };
        var vehicle = new IndividualBus { Bus = bus, BusCode = $"PT-{id[..8]}", TotalPassengerCapacity = seats, Status = "active" };
        var driver = new User { Name = "Crew Member", Email = $"{id}@crew.test", FriendCode = id[..5].ToUpperInvariant(), PasswordHash = "x", Role = UserRoles.Driver };
        db.Users.Add(driver);
        db.DriverProfiles.Add(new DriverProfile
        {
            User = driver, DateOfBirth = new DateOnly(1990, 1, 1), LicenseNumberHash = id + "l", NidNumberHash = id + "n", LicenseType = "Professional",
            LicenseExpiryDate = new DateOnly(2032, 1, 1), DrivingExperienceYears = 5, EmploymentType = "Full-time",
            VerificationStatus = DriverVerificationStatus.Approved, AccountStatus = DriverAccountStatus.Active,
        });
        db.IndividualBuses.Add(vehicle);
        db.DriverBusAssignments.Add(new DriverBusAssignment { Driver = driver, Bus = bus, IndividualBus = vehicle, IsActive = true });
        var session = new UserSession { User = driver, CreatedAt = DateTime.UtcNow, ExpiresAt = tokens.NewExpiry() };
        db.UserSessions.Add(session);
        await db.SaveChangesAsync();
        scope.ServiceProvider.GetRequiredService<BusRouteCache>().Invalidate();
        return (vehicle.Id, server.ClientFor(tokens.CreateToken(driver, session)), driver.Id);
    }

    private static object Point(string name, double lat, double lng) => new { name, lat = lat + 0.01, lng };
    private static readonly object Rampura = Point("Rampura", 23.7612, 90.4207);
    private static readonly object Farmgate = Point("Farmgate", 23.7575, 90.3897);
    private static readonly object MerulBadda = Point("Merul Badda", 23.7720, 90.4255);

    private static Task<HttpResponseMessage> Book(HttpClient passenger, Guid vehicleId, object? pickup = null, object? destination = null) =>
        passenger.PostAsJsonAsync("/api/bookings", new { vehicleId, pickup = pickup ?? Rampura, destination = destination ?? Farmgate });

    private async Task<(int Current, int Reserved)> SeatsAsync(Guid vehicleId)
    {
        await using var scope = server.Scope();
        var v = await scope.ServiceProvider.GetRequiredService<AppDbContext>().IndividualBuses.AsNoTracking().SingleAsync(x => x.Id == vehicleId);
        return (v.CurrentPassengerCount, v.ReservedSeats);
    }

    [SkippableFact]
    public async Task A_passenger_books_and_the_crew_takes_them_from_pickup_to_drop_off_with_cash()
    {
        RequireServer();
        var (vehicleId, crew, crewId) = await BusWithCrewAsync(seats: 3);
        var (passengerUser, passenger) = await server.CreateUserAsync();

        // Only buses whose route passes Rampura and then Farmgate are offered.
        var query = "/api/bookings/available-buses?pickupName=Rampura&pickupLat=23.7712&pickupLng=90.4207&destinationName=Farmgate&destinationLat=23.7675&destinationLng=90.3897";
        var available = (await JsonOf(await passenger.GetAsync(query))).GetProperty("data");
        var offer = available.EnumerateArray().Single(b => b.GetProperty("vehicleId").GetGuid() == vehicleId);
        Assert.Equal(3, offer.GetProperty("freeSeats").GetInt32());
        Assert.False(offer.GetProperty("live").GetBoolean()); // no GPS shared: no made-up arrival time
        Assert.Equal(JsonValueKind.Null, offer.GetProperty("etaMinutes").ValueKind);

        var created = await Book(passenger, vehicleId);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var booking = (await JsonOf(created)).GetProperty("data");
        var code = booking.GetProperty("bookingId").GetString()!;
        Assert.Matches("^SD-\\d{4}-[A-Z0-9]{6}$", code);
        Assert.Equal("PENDING", booking.GetProperty("status").GetString());
        Assert.Equal("PENDING", booking.GetProperty("paymentStatus").GetString());
        Assert.Equal("CASH", booking.GetProperty("paymentMethod").GetString());
        Assert.Equal((0, 0), await SeatsAsync(vehicleId)); // a request holds no seat yet

        // One active booking per passenger.
        Assert.Equal(HttpStatusCode.Conflict, (await Book(passenger, vehicleId)).StatusCode);

        // The crew sees the request and accepts it: a seat is held.
        var queue = (await JsonOf(await crew.GetAsync("/api/driver/bookings"))).GetProperty("data");
        var request = queue.EnumerateArray().Single(b => b.GetProperty("bookingId").GetString() == code);
        Assert.Equal(passengerUser.Name, request.GetProperty("passenger").GetProperty("name").GetString());
        Assert.Equal(HttpStatusCode.OK, (await crew.PostAsync($"/api/driver/bookings/{code}/accept", null)).StatusCode);
        Assert.Equal((0, 1), await SeatsAsync(vehicleId));
        Assert.Equal(HttpStatusCode.Conflict, (await crew.PostAsync($"/api/driver/bookings/{code}/accept", null)).StatusCode);

        // Cash cannot be confirmed before boarding; the drop-off cannot come before it either.
        Assert.Equal(HttpStatusCode.Conflict, (await crew.PostAsync($"/api/driver/bookings/{code}/confirm-payment", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await crew.PostAsync($"/api/driver/bookings/{code}/complete", null)).StatusCode);

        // The passenger shows the ID; the conductor types it in any way and finds the booking.
        var found = (await JsonOf(await crew.GetAsync($"/api/driver/bookings/search/{code.ToLowerInvariant().Replace("-", " ")}"))).GetProperty("data");
        Assert.Equal("ACCEPTED", found.GetProperty("status").GetString());

        // Boarding: the held seat becomes an occupied seat; the fare is still unpaid.
        var boarded = (await JsonOf(await crew.PostAsync($"/api/driver/bookings/{code}/boarding", null))).GetProperty("data");
        Assert.Equal("BOARDED", boarded.GetProperty("status").GetString());
        Assert.Equal("PENDING", boarded.GetProperty("paymentStatus").GetString());
        Assert.Equal((1, 0), await SeatsAsync(vehicleId));
        Assert.Equal(HttpStatusCode.Conflict, (await crew.PostAsync($"/api/driver/bookings/{code}/boarding", null)).StatusCode); // never twice
        Assert.Equal(HttpStatusCode.Conflict, (await passenger.PutAsync($"/api/bookings/{code}/cancel", null)).StatusCode); // too late to cancel

        // Cash, then drop-off.
        Assert.Equal(HttpStatusCode.OK, (await crew.PostAsync($"/api/driver/bookings/{code}/confirm-payment", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await crew.PostAsync($"/api/driver/bookings/{code}/confirm-payment", null)).StatusCode);
        var done = (await JsonOf(await crew.PostAsync($"/api/driver/bookings/{code}/complete", null))).GetProperty("data");
        Assert.Equal("COMPLETED", done.GetProperty("status").GetString());
        Assert.Equal("PAID", done.GetProperty("paymentStatus").GetString());
        Assert.Equal((0, 0), await SeatsAsync(vehicleId));

        // The passenger's history, the crew's summary and the admin's cash report all show it.
        var mine = (await JsonOf(await passenger.GetAsync("/api/bookings/my-bookings"))).GetProperty("data");
        Assert.Equal("COMPLETED", mine.EnumerateArray().Single(b => b.GetProperty("bookingId").GetString() == code).GetProperty("status").GetString());
        var summary = (await JsonOf(await crew.GetAsync("/api/driver/bookings/summary"))).GetProperty("data");
        Assert.Equal(1, summary.GetProperty("paidCount").GetInt32());
        await using (var scope = server.Scope())
        {
            var row = await scope.ServiceProvider.GetRequiredService<AppDbContext>().BusBookings.AsNoTracking().SingleAsync(b => b.Code == code);
            Assert.Equal(crewId, row.PaymentConfirmedBy);
            Assert.NotNull(row.PaymentConfirmedAt);
            Assert.NotNull(row.BoardedAt);
            Assert.NotNull(row.CompletedAt);
        }
        var (_, admin) = await server.CreateAdminAsync();
        var report = (await JsonOf(await admin.GetAsync("/api/admin/bookings/daily-collections"))).GetProperty("data");
        Assert.True(report.GetProperty("paidBookings").GetInt32() >= 1);
    }

    [SkippableFact]
    public async Task Two_passengers_never_get_the_last_seat()
    {
        RequireServer();
        var (vehicleId, crew, _) = await BusWithCrewAsync(seats: 1);
        var (_, first) = await server.CreateUserAsync();
        var (_, second) = await server.CreateUserAsync();
        var a = (await JsonOf(await Book(first, vehicleId))).GetProperty("data").GetProperty("bookingId").GetString();
        var b = (await JsonOf(await Book(second, vehicleId))).GetProperty("data").GetProperty("bookingId").GetString();

        // Both accepts at once: exactly one wins the seat.
        var results = await Task.WhenAll(crew.PostAsync($"/api/driver/bookings/{a}/accept", null), crew.PostAsync($"/api/driver/bookings/{b}/accept", null));
        Assert.Equal(1, results.Count(r => r.StatusCode == HttpStatusCode.OK));
        Assert.Equal((0, 1), await SeatsAsync(vehicleId));

        // A full bus is not offered and cannot be booked.
        var (_, third) = await server.CreateUserAsync();
        Assert.Equal(HttpStatusCode.Conflict, (await Book(third, vehicleId)).StatusCode);

        // The passenger who got the seat cancels: the seat is free again.
        var winner = results[0].StatusCode == HttpStatusCode.OK ? (first, a) : (second, b);
        Assert.Equal(HttpStatusCode.OK, (await winner.Item1.PutAsync($"/api/bookings/{winner.Item2}/cancel", null)).StatusCode);
        Assert.Equal((0, 0), await SeatsAsync(vehicleId));
    }

    [SkippableFact]
    public async Task Wrong_routes_other_crews_and_other_passengers_are_refused()
    {
        RequireServer();
        var (vehicleId, crew, _) = await BusWithCrewAsync(seats: 5);
        var (_, otherCrew, _) = await BusWithCrewAsync(seats: 5);
        var (_, passenger) = await server.CreateUserAsync();
        var (_, stranger) = await server.CreateUserAsync();

        // A one-way route never goes backwards, and a place off the route is never matched.
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Book(passenger, vehicleId, Farmgate, Rampura)).StatusCode);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await Book(passenger, vehicleId, new { name = "Mirpur 10", lat = 23.8069, lng = 90.3687 })).StatusCode);

        var code = (await JsonOf(await Book(passenger, vehicleId, MerulBadda))).GetProperty("data").GetProperty("bookingId").GetString();

        // Another bus's crew cannot see or act on it; a passenger cannot use the crew endpoints at all.
        Assert.Equal(HttpStatusCode.NotFound, (await otherCrew.GetAsync($"/api/driver/bookings/search/{code}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await otherCrew.PostAsync($"/api/driver/bookings/{code}/accept", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await passenger.PostAsync($"/api/driver/bookings/{code}/accept", null)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await passenger.GetAsync("/api/admin/bookings")).StatusCode);

        // Another passenger cannot read or cancel it.
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.GetAsync($"/api/bookings/{code}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await stranger.PutAsync($"/api/bookings/{code}/cancel", null)).StatusCode);

        // Rejected with a reason, the passenger can book again; crew cannot book for themselves.
        Assert.Equal(HttpStatusCode.OK, (await crew.PostAsJsonAsync($"/api/driver/bookings/{code}/reject", new { reason = "Bus is full of luggage." })).StatusCode);
        var rejected = (await JsonOf(await passenger.GetAsync($"/api/bookings/{code}"))).GetProperty("data");
        Assert.Equal("REJECTED", rejected.GetProperty("status").GetString());
        Assert.Equal(HttpStatusCode.Created, (await Book(passenger, vehicleId)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Book(crew, vehicleId)).StatusCode);

        // Calling off an accepted pickup needs a reason, and frees the seat.
        var active = (await JsonOf(await passenger.GetAsync("/api/bookings/active"))).GetProperty("data").GetProperty("bookingId").GetString();
        await crew.PostAsync($"/api/driver/bookings/{active}/accept", null);
        Assert.Equal(HttpStatusCode.BadRequest, (await crew.PostAsJsonAsync($"/api/driver/bookings/{active}/cancel-pickup", new { reason = " " })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await crew.PostAsJsonAsync($"/api/driver/bookings/{active}/cancel-pickup", new { reason = "Road closed at Rampura." })).StatusCode);
        Assert.Equal((0, 0), await SeatsAsync(vehicleId));
    }

    [SkippableFact]
    public async Task Unanswered_requests_expire_and_accepted_ones_give_their_seat_back()
    {
        RequireServer();
        var (vehicleId, crew, _) = await BusWithCrewAsync(seats: 2);
        var (_, first) = await server.CreateUserAsync();
        var (_, second) = await server.CreateUserAsync();
        var pending = (await JsonOf(await Book(first, vehicleId))).GetProperty("data").GetProperty("bookingId").GetString();
        var accepted = (await JsonOf(await Book(second, vehicleId))).GetProperty("data").GetProperty("bookingId").GetString();
        await crew.PostAsync($"/api/driver/bookings/{accepted}/accept", null);
        Assert.Equal((0, 1), await SeatsAsync(vehicleId));

        await using (var scope = server.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            await db.BusBookings.Where(b => b.Code == pending || b.Code == accepted)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.ExpiresAt, DateTime.UtcNow.AddMinutes(-1)));
        }
        Assert.Equal("EXPIRED", (await JsonOf(await first.GetAsync($"/api/bookings/{pending}"))).GetProperty("data").GetProperty("status").GetString());
        Assert.Equal("EXPIRED", (await JsonOf(await second.GetAsync($"/api/bookings/{accepted}"))).GetProperty("data").GetProperty("status").GetString());
        Assert.Equal((0, 0), await SeatsAsync(vehicleId));
        Assert.Equal(HttpStatusCode.Conflict, (await crew.PostAsync($"/api/driver/bookings/{accepted}/boarding", null)).StatusCode);
    }
}
