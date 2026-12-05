using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartCommute.Server.Data;
using SmartCommute.Server.Models;
using SmartCommute.Server.Services;

namespace SmartCommute.Tests;

// Live fleet tracking: the status, delay and deviation rules, without a database.
public class FleetStatusRuleTests
{
    private static readonly FleetTrackingOptions O = new();
    private static readonly DateTime Now = new(2026, 12, 5, 8, 0, 0, DateTimeKind.Utc);

    private static FleetStatusInput OnTrip(double? speed = 20, int fixSecondsAgo = 5, IReadOnlyList<FleetPoint>? points = null, bool sharing = true,
        DateTime? scheduledArrival = null, DateTime? actualDeparture = null, double? travelled = null, double? remaining = null) =>
        new(DriverTripStatus.InProgress, Now.AddMinutes(-30), scheduledArrival ?? Now.AddMinutes(30), actualDeparture ?? Now.AddMinutes(-30),
            sharing, Now.AddSeconds(-fixSecondsAgo), 23.7578, 90.3897, speed, 10, points ?? [], travelled, remaining, true);

    // Points every 30 seconds over the last few minutes, all at (nearly) the same place.
    private static List<FleetPoint> StoodStill(int minutes, double drift = 0.00005) => Enumerable.Range(0, minutes * 2 + 1)
        .Select(i => new FleetPoint(Now.AddSeconds(-30 * i), 23.7578 + (i % 2 == 0 ? drift : -drift), 90.3897, 0)).ToList();

    [Fact]
    public void A_bus_with_speed_is_running()
    {
        var r = FleetStatusRules.Compute(OnTrip(speed: 25), Now, O);
        Assert.Equal(FleetBusStatus.Running, r.Status);
        Assert.False(r.GpsOffline);
    }

    [Fact]
    public void A_bus_is_stopped_only_after_standing_still_for_the_whole_period()
    {
        // Two minutes still (less than StoppedMinutes = 3): a red light, still running.
        Assert.Equal(FleetBusStatus.Running, FleetStatusRules.Compute(OnTrip(speed: 0, points: StoodStill(2)), Now, O).Status);
        // Four minutes within a few metres (GPS drift): stopped.
        Assert.Equal(FleetBusStatus.Stopped, FleetStatusRules.Compute(OnTrip(speed: 0, points: StoodStill(4)), Now, O).Status);
    }

    [Fact]
    public void Gps_noise_does_not_count_as_moving_but_real_movement_does()
    {
        // ~20 m of drift around the same spot: still stopped.
        Assert.Equal(FleetBusStatus.Stopped, FleetStatusRules.Compute(OnTrip(speed: 0, points: StoodStill(4, 0.0002)), Now, O).Status);
        // A point 300 m away within the window: it moved, so running.
        var moved = StoodStill(4);
        moved.Add(new FleetPoint(Now.AddMinutes(-2), 23.7605, 90.3897, 0));
        Assert.Equal(FleetBusStatus.Running, FleetStatusRules.Compute(OnTrip(speed: 0, points: moved), Now, O).Status);
    }

    [Fact]
    public void No_recent_position_is_gps_offline_never_stopped()
    {
        var old = FleetStatusRules.Compute(OnTrip(speed: 0, fixSecondsAgo: 300, points: StoodStill(4)), Now, O);
        Assert.Equal(FleetBusStatus.GpsOffline, old.Status);
        Assert.True(old.GpsOffline);
        Assert.Equal(FleetBusStatus.GpsOffline, FleetStatusRules.Compute(OnTrip(sharing: false), Now, O).Status);
    }

    [Fact]
    public void A_late_trip_is_delayed()
    {
        // Past the scheduled arrival by 15 minutes.
        var late = FleetStatusRules.Compute(OnTrip(scheduledArrival: Now.AddMinutes(-15)), Now, O);
        Assert.Equal(FleetBusStatus.Delayed, late.Status);
        Assert.Equal(15, late.DelayMinutes);

        // 5 km driven in 30 minutes (10 km/h) with 10 km left: about an hour to go, 30 minutes after the schedule.
        var slow = FleetStatusRules.Compute(OnTrip(travelled: 5, remaining: 10), Now, O);
        Assert.True(slow.IsDelayed);
        Assert.NotNull(slow.EstimatedArrival);
        Assert.InRange(slow.DelayMinutes!.Value, 29, 31);

        // On time: 10 km driven in 30 minutes with 5 km left arrives before the schedule.
        var onTime = FleetStatusRules.Compute(OnTrip(travelled: 10, remaining: 5), Now, O);
        Assert.False(onTime.IsDelayed);
        Assert.Equal(FleetBusStatus.Running, onTime.Status);
    }

    [Fact]
    public void No_arrival_estimate_without_enough_driving()
    {
        var r = FleetStatusRules.Compute(OnTrip(travelled: 0.3, remaining: 12), Now, O);
        Assert.Null(r.EstimatedArrival);
    }

    [Fact]
    public void A_trip_that_has_not_started_is_delayed_once_late_to_leave()
    {
        FleetStatusInput Scheduled(int minutesAgo) => new(DriverTripStatus.Scheduled, Now.AddMinutes(-minutesAgo), Now.AddMinutes(60), null,
            false, null, null, null, null, null, [], null, null, true);
        Assert.Equal(FleetBusStatus.Scheduled, FleetStatusRules.Compute(Scheduled(5), Now, O).Status);
        Assert.Equal(FleetBusStatus.Delayed, FleetStatusRules.Compute(Scheduled(20), Now, O).Status);
    }

    [Fact]
    public void Without_a_driver_or_a_trip_the_bus_is_not_followed()
    {
        var noDriver = new FleetStatusInput(null, null, null, null, false, null, null, null, null, null, [], null, null, false);
        Assert.Equal(FleetBusStatus.NoDriver, FleetStatusRules.Compute(noDriver, Now, O).Status);
        Assert.Equal(FleetBusStatus.Idle, FleetStatusRules.Compute(noDriver with { HasDriver = true }, Now, O).Status);
    }

    [Fact]
    public void A_deviation_needs_several_fixes_and_raises_one_alert()
    {
        // One noisy fix far away: no alert yet.
        var first = FleetStatusRules.Deviation(0, 900, false, O);
        Assert.False(first.Open);
        // A second one in a row: alert.
        var second = FleetStatusRules.Deviation(first.Streak, 900, false, O);
        Assert.True(second.Open);
        // Still off route with the alert going on: no second alert.
        Assert.False(FleetStatusRules.Deviation(second.Streak, 1200, true, O).Open);
        // Between the return margin and the threshold nothing changes.
        var edge = FleetStatusRules.Deviation(second.Streak, 400, true, O);
        Assert.False(edge.Close);
        Assert.False(edge.Open);
        // Back on route: the alert ends.
        Assert.True(FleetStatusRules.Deviation(edge.Streak, 100, true, O).Close);
    }

    [Fact]
    public void Path_points_are_thinned()
    {
        Assert.True(FleetStatusRules.KeepPoint(null, null, null, 23.75, 90.39, Now, O));
        Assert.False(FleetStatusRules.KeepPoint(Now.AddSeconds(-5), 23.75, 90.39, 23.7501, 90.39, Now, O)); // 11 m, 5 s
        Assert.True(FleetStatusRules.KeepPoint(Now.AddSeconds(-5), 23.75, 90.39, 23.751, 90.39, Now, O)); // 111 m
        Assert.True(FleetStatusRules.KeepPoint(Now.AddSeconds(-20), 23.75, 90.39, 23.75, 90.39, Now, O)); // 20 s
    }
}

// The whole flow against a real server: owner and driver accounts, linking, isolation between companies, alerts.
[Collection(ServerCollection.Name)]
public class FleetTrackingFlowTests(TestServerFixture server)
{
    private void RequireServer() => Skip.If(server.Factory is null, server.SkipReason);

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private async Task<(Guid OwnerId, Guid BusId, HttpClient Client)> OwnerWithBusAsync()
    {
        await using var scope = server.Scope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tokens = scope.ServiceProvider.GetRequiredService<JwtTokenService>();
        var id = Guid.NewGuid().ToString("N");
        var user = new User { Name = "Owner", Email = $"{id}@owner.test", FriendCode = id[..5].ToUpperInvariant(), PasswordHash = "x", Role = UserRoles.BusOwner };
        var owner = new TransportOwner
        {
            User = user, OrganizationName = $"Fleet {id[..6]}", OrganizationType = TransportOrganizationTypes.Individual, OfficeAddress = "Gulshan",
            NidNumberHash = id, NidNumberEncrypted = "x", VerificationStatus = TransportOwnerStatus.Approved,
        };
        var bus = new OwnerBus
        {
            TransportOwner = owner, RegistrationNumber = $"Dhaka Metro-Ba {id[..8]}", RegistrationKey = $"DHAKAMETROBA{id[..10].ToUpperInvariant()}",
            Model = "Hino", Capacity = 40, ImageStorageKey = "x", ImageContentType = "image/png",
        };
        var session = new UserSession { User = user, CreatedAt = DateTime.UtcNow, ExpiresAt = tokens.NewExpiry() };
        db.AddRange(user, owner, bus, session);
        await db.SaveChangesAsync();
        return (owner.Id, bus.Id, server.ClientFor(tokens.CreateToken(user, session)));
    }

    private async Task<(Guid DriverId, string Email, HttpClient Client, Guid RouteId, Guid TripId)> DriverOnTripAsync(bool started = true, int departedMinutesAgo = 5)
    {
        await using var scope = server.Scope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tokens = scope.ServiceProvider.GetRequiredService<JwtTokenService>();
        var id = Guid.NewGuid().ToString("N");
        var user = new User { Name = "Fleet Driver", Email = $"{id}@driver.test", FriendCode = id[..5].ToUpperInvariant(), PasswordHash = "x", Role = UserRoles.Driver };
        db.Users.Add(user);
        db.DriverProfiles.Add(new DriverProfile
        {
            User = user, DateOfBirth = new DateOnly(1990, 1, 1), LicenseNumberHash = id + "l", NidNumberHash = id + "n", LicenseType = "Professional",
            LicenseExpiryDate = new DateOnly(2032, 1, 1), DrivingExperienceYears = 5, EmploymentType = "Full-time",
            VerificationStatus = DriverVerificationStatus.Approved, AccountStatus = DriverAccountStatus.Active,
        });
        var route = await db.Buses.Include(b => b.Stops).Where(b => b.Stops.Count >= 2).OrderBy(b => b.RouteNumber).FirstAsync();
        db.DriverBusAssignments.Add(new DriverBusAssignment { Driver = user, BusId = route.Id, IsActive = true });
        var now = DateTime.UtcNow;
        var trip = new DriverTrip
        {
            Id = Guid.NewGuid(), Driver = user, BusId = route.Id, ScheduleDate = DateOnly.FromDateTime(now), TripNumber = 1, StartStop = "A", EndStop = "B",
            ScheduledDeparture = now.AddMinutes(-departedMinutesAgo), ScheduledArrival = now.AddMinutes(55),
            Status = started ? DriverTripStatus.InProgress : DriverTripStatus.Scheduled, ActualDeparture = started ? now.AddMinutes(-departedMinutesAgo) : null,
        };
        db.DriverTrips.Add(trip);
        var session = new UserSession { User = user, CreatedAt = now, ExpiresAt = tokens.NewExpiry() };
        db.UserSessions.Add(session);
        await db.SaveChangesAsync();
        return (user.Id, user.Email, server.ClientFor(tokens.CreateToken(user, session)), route.Id, trip.Id);
    }

    private static object Fix(double lat, double lng) => new { latitude = lat, longitude = lng, accuracy = 12, speed = 22, heading = 170 };

    private async Task<BusStop> FirstStopAsync(Guid routeId)
    {
        await using var scope = server.Scope();
        return await scope.ServiceProvider.GetRequiredService<AppDbContext>().BusStops.Where(s => s.BusId == routeId).OrderBy(s => s.Order).FirstAsync();
    }

    // A place in Dhaka at least 2 km from the route.
    private async Task<(double Lat, double Lng)> FarFromRouteAsync(Guid routeId)
    {
        await using var scope = server.Scope();
        var stops = await scope.ServiceProvider.GetRequiredService<AppDbContext>().BusStops.Where(s => s.BusId == routeId).OrderBy(s => s.Order).ToListAsync();
        for (var lat = 23.60; lat <= 24.05; lat += 0.05)
        {
            for (var lng = 90.20; lng <= 90.65; lng += 0.05)
            {
                if (RouteProgress.Compute(stops, lat, lng) is { OffRouteMeters: > 2000 })
                {
                    return (lat, lng);
                }
            }
        }
        throw new InvalidOperationException("No point far from the route.");
    }

    private static async Task<JsonElement> BusOf(HttpClient owner, Guid busId) =>
        (await JsonOf(await owner.GetAsync("/api/tracking/owner/buses"))).GetProperty("data").EnumerateArray().First(b => b.GetProperty("id").GetGuid() == busId);

    [SkippableFact]
    public async Task The_owner_sees_the_driver_only_after_they_accept()
    {
        RequireServer();
        var (_, busId, owner) = await OwnerWithBusAsync();
        var (_, email, driver, _, _) = await DriverOnTripAsync();
        Assert.Equal(HttpStatusCode.OK, (await driver.PostAsync("/api/live-location/start", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await driver.PostAsJsonAsync("/api/live-location/update", Fix(23.7578, 90.3897))).StatusCode);

        Assert.Equal(HttpStatusCode.NotFound, (await owner.PutAsJsonAsync($"/api/tracking/bus/{busId}/driver", new { contact = "nobody@example.com" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.PutAsJsonAsync($"/api/tracking/bus/{busId}/driver", new { contact = email.ToUpperInvariant() })).StatusCode);
        var pending = await BusOf(owner, busId);
        Assert.Equal("NO_DRIVER", pending.GetProperty("status").GetString());
        Assert.Equal(JsonValueKind.Null, pending.GetProperty("location").ValueKind);

        var links = (await JsonOf(await driver.GetAsync("/api/tracking/driver/links"))).GetProperty("data");
        Assert.Equal("PENDING", links[0].GetProperty("linkStatus").GetString());
        Assert.Equal(HttpStatusCode.OK, (await driver.PostAsJsonAsync($"/api/tracking/driver/links/{busId}/respond", new { accept = true })).StatusCode);

        var live = await BusOf(owner, busId);
        Assert.Equal("RUNNING", live.GetProperty("status").GetString());
        Assert.Equal(23.7578, live.GetProperty("location").GetProperty("lat").GetDouble(), 4);
        Assert.Equal("Fleet Driver", live.GetProperty("driver").GetProperty("name").GetString());
        // Name only: no e-mail or phone reaches the owner.
        Assert.DoesNotContain(email, live.ToString());

        // The driver can leave; the owner stops seeing them.
        Assert.Equal(HttpStatusCode.OK, (await driver.DeleteAsync($"/api/tracking/driver/links/{busId}")).StatusCode);
        Assert.Equal("NO_DRIVER", (await BusOf(owner, busId)).GetProperty("status").GetString());
    }

    [SkippableFact]
    public async Task Another_company_cannot_see_or_change_the_fleet()
    {
        RequireServer();
        var (_, busId, ownerA) = await OwnerWithBusAsync();
        var (_, _, ownerB) = await OwnerWithBusAsync();
        var listB = (await JsonOf(await ownerB.GetAsync("/api/tracking/owner/buses"))).GetProperty("data");
        Assert.DoesNotContain(listB.EnumerateArray(), b => b.GetProperty("id").GetGuid() == busId);
        Assert.Equal(HttpStatusCode.NotFound, (await ownerB.GetAsync($"/api/tracking/bus/{busId}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ownerB.GetAsync($"/api/tracking/bus/{busId}/history")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await ownerB.DeleteAsync($"/api/tracking/bus/{busId}/driver")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await ownerA.GetAsync($"/api/tracking/bus/{busId}")).StatusCode);

        // Commuters, drivers and signed-out callers get nothing.
        var (_, commuter) = await server.CreateUserAsync();
        var (_, _, driver, _, _) = await DriverOnTripAsync();
        Assert.Equal(HttpStatusCode.Forbidden, (await commuter.GetAsync("/api/tracking/owner/buses")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await driver.GetAsync("/api/tracking/alerts")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.ClientFor(null).GetAsync("/api/tracking/owner/buses")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await commuter.GetAsync("/api/tracking/driver/links")).StatusCode);
    }

    [SkippableFact]
    public async Task Leaving_the_route_raises_one_alert_that_ends_back_on_route()
    {
        RequireServer();
        var (_, busId, owner) = await OwnerWithBusAsync();
        var (driverId, email, driver, routeId, tripId) = await DriverOnTripAsync();
        await owner.PutAsJsonAsync($"/api/tracking/bus/{busId}/driver", new { contact = email });
        await driver.PostAsJsonAsync($"/api/tracking/driver/links/{busId}/respond", new { accept = true });
        await driver.PostAsync("/api/live-location/start", null);

        var stop = await FirstStopAsync(routeId);
        var far = await FarFromRouteAsync(routeId);
        var now = DateTime.UtcNow;
        // Fixes are written straight to the row (the update endpoint throttles quick repeats) and recorded in order.
        async Task FixAsync(double lat, double lng, int second)
        {
            await using var scope = server.Scope();
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var row = await db.LiveLocations.FirstAsync(l => l.TripId == tripId);
            row.Latitude = lat;
            row.Longitude = lng;
            row.LastUpdatedAt = now.AddSeconds(second);
            await db.SaveChangesAsync();
            await scope.ServiceProvider.GetRequiredService<FleetTrackingService>().RecordAsync(driverId, now.AddSeconds(second));
        }
        await FixAsync(stop.Lat, stop.Lng, 0);
        await FixAsync(far.Lat, far.Lng, 20);
        await FixAsync(far.Lat, far.Lng, 40);
        await FixAsync(far.Lat + 0.001, far.Lng, 60);
        await FixAsync(far.Lat, far.Lng + 0.001, 80);

        var alerts = (await JsonOf(await owner.GetAsync("/api/tracking/alerts?type=ROUTE_DEVIATION"))).GetProperty("data");
        Assert.Equal(1, alerts.GetArrayLength()); // one continuous deviation, one alert
        Assert.True(alerts[0].GetProperty("ongoing").GetBoolean());
        Assert.Equal("Fleet Driver", alerts[0].GetProperty("driverName").GetString());
        Assert.True((await BusOf(owner, busId)).GetProperty("deviation").GetProperty("active").GetBoolean());

        await FixAsync(stop.Lat, stop.Lng, 100);
        var ended = (await JsonOf(await owner.GetAsync("/api/tracking/alerts?type=ROUTE_DEVIATION"))).GetProperty("data")[0];
        Assert.False(ended.GetProperty("ongoing").GetBoolean());

        var alertId = ended.GetProperty("id").GetGuid();
        var (_, _, otherOwner) = await OwnerWithBusAsync();
        Assert.Equal(HttpStatusCode.NotFound, (await otherOwner.PatchAsync($"/api/tracking/alerts/{alertId}/resolve", null)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.PatchAsync($"/api/tracking/alerts/{alertId}/resolve", null)).StatusCode);
        Assert.Equal(0, (await JsonOf(await owner.GetAsync("/api/tracking/alerts?state=open"))).GetProperty("open").GetInt32());

        // The path was kept.
        var history = await JsonOf(await owner.GetAsync($"/api/tracking/bus/{busId}/history"));
        Assert.True(history.GetProperty("count").GetInt32() >= 3);
    }

    [SkippableFact]
    public async Task The_monitor_raises_gps_offline_and_delay_alerts_once()
    {
        RequireServer();
        var (_, offlineBus, owner) = await OwnerWithBusAsync();
        var (_, offlineEmail, offlineClient, _, offlineTrip) = await DriverOnTripAsync();
        await owner.PutAsJsonAsync($"/api/tracking/bus/{offlineBus}/driver", new { contact = offlineEmail });
        await offlineClient.PostAsJsonAsync($"/api/tracking/driver/links/{offlineBus}/respond", new { accept = true });
        await offlineClient.PostAsync("/api/live-location/start", null);
        await offlineClient.PostAsJsonAsync("/api/live-location/update", Fix(23.7578, 90.3897));

        var now = DateTime.UtcNow.AddMinutes(10); // ten minutes without an update
        await using (var scope = server.Scope())
        {
            var fleet = scope.ServiceProvider.GetRequiredService<FleetTrackingService>();
            await fleet.SweepAsync(now);
            await fleet.SweepAsync(now.AddSeconds(30));
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(1, await db.FleetAlerts.CountAsync(a => a.TripId == offlineTrip && a.Type == FleetAlertTypes.GpsOffline));
        }

        // A trip that should have left 30 minutes ago and has not started is delayed.
        var (_, lateBus, lateOwner) = await OwnerWithBusAsync();
        var (_, lateEmail, lateClient, _, lateTrip) = await DriverOnTripAsync(started: false, departedMinutesAgo: 30);
        await lateOwner.PutAsJsonAsync($"/api/tracking/bus/{lateBus}/driver", new { contact = lateEmail });
        await lateClient.PostAsJsonAsync($"/api/tracking/driver/links/{lateBus}/respond", new { accept = true });
        Assert.Equal("DELAYED", (await BusOf(lateOwner, lateBus)).GetProperty("status").GetString());
        await using (var scope = server.Scope())
        {
            var fleet = scope.ServiceProvider.GetRequiredService<FleetTrackingService>();
            await fleet.SweepAsync(DateTime.UtcNow);
            await fleet.SweepAsync(DateTime.UtcNow.AddSeconds(30));
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            Assert.Equal(1, await db.FleetAlerts.CountAsync(a => a.TripId == lateTrip && a.Type == FleetAlertTypes.Delayed));
        }
    }
}
