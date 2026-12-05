using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartCommute.Server.Data;
using SmartCommute.Server.Models;
using SmartCommute.Server.Services;

namespace SmartCommute.Tests;

// Fuel & expense management: the money rules, without a database.
public class FinanceCalculatorTests
{
    private static readonly Guid BusA = Guid.NewGuid();
    private static readonly Guid BusB = Guid.NewGuid();
    private static readonly Guid RouteX = Guid.NewGuid();
    private static readonly Guid RouteY = Guid.NewGuid();
    private static readonly DateOnly From = new(2026, 11, 1);
    private static readonly DateOnly To = new(2026, 11, 30);
    private static readonly List<FinanceBus> Buses = [new(BusA, "BUS-A"), new(BusB, "BUS-B")];

    private static FinanceEntry Rev(Guid bus, decimal amount, DateOnly day, Guid? trip = null, string source = RevenueSources.TicketCash) =>
        new(FinanceKinds.Revenue, source, bus, trip, day, amount, Guid.NewGuid());

    private static FinanceEntry Exp(Guid bus, string category, decimal amount, DateOnly day, Guid? trip = null) =>
        new(FinanceKinds.Expense, category, bus, trip, day, amount, Guid.NewGuid());

    private static FinanceEntry Fuel(Guid bus, decimal amount, DateOnly day, decimal litres = 40, Guid? trip = null) =>
        new(FinanceKinds.Expense, ExpenseCategories.Fuel, bus, trip, day, amount, Guid.NewGuid(), litres, FuelUnits.Litre);

    [Fact]
    public void Fuel_total_is_quantity_times_unit_price_rounded_to_the_poisha()
    {
        Assert.Equal(4200m, FinanceRules.FuelTotal(40m, 105m));
        Assert.Equal(1234.38m, FinanceRules.FuelTotal(12.5m, 98.75m)); // 1234.375 rounds up
    }

    [Fact]
    public void Fuel_records_are_checked_before_saving()
    {
        Assert.Null(FinanceRules.Fuel(FuelTypes.Diesel, FuelUnits.Litre, 40, 105, "Meghna Filling Station", null));
        Assert.NotNull(FinanceRules.Fuel(FuelTypes.Cng, FuelUnits.Litre, 10, 43, "Station", null));
        Assert.NotNull(FinanceRules.Fuel(FuelTypes.Diesel, FuelUnits.Litre, 0, 105, "Station", null));
        Assert.NotNull(FinanceRules.Fuel(FuelTypes.Diesel, FuelUnits.Litre, 40.123m, 105, "Station", null));
        Assert.NotNull(FinanceRules.Fuel(FuelTypes.Diesel, FuelUnits.Litre, 40, 105, " ", null));
        Assert.NotNull(FinanceRules.Fuel("COAL", FuelUnits.Litre, 40, 105, "Station", null));
        Assert.NotNull(FinanceRules.Day(new DateOnly(2026, 12, 6), new DateOnly(2026, 12, 5)));
        Assert.Null(FinanceRules.Day(new DateOnly(2026, 12, 5), new DateOnly(2026, 12, 5)));
        Assert.NotNull(FinanceRules.Amount(0));
    }

    [Fact]
    public void Totals_profit_and_margin_add_up_and_records_outside_the_range_are_left_out()
    {
        var entries = new List<FinanceEntry>
        {
            Rev(BusA, 10_000, new(2026, 11, 3)), Rev(BusA, 500, new(2026, 11, 4), source: RevenueSources.App),
            Fuel(BusA, 4_200, new(2026, 11, 3)), Exp(BusA, ExpenseCategories.Driver, 1_000, new(2026, 11, 3)),
            Exp(BusA, ExpenseCategories.Toll, 300, new(2026, 11, 3)),
            Rev(BusA, 99_999, new(2026, 10, 31)), Fuel(BusA, 88_888, new(2026, 12, 1)),
        };
        var r = FinanceCalculator.Build(From, To, Buses, [], entries);

        Assert.Equal(10_500m, r.Totals.Revenue);
        Assert.Equal(500m, r.Totals.AppRevenue);
        Assert.Equal(10_000m, r.Totals.ManualRevenue);
        Assert.Equal(5_500m, r.Totals.Expenses);
        Assert.Equal(5_000m, r.Totals.Profit);
        Assert.Equal(47.6m, r.Totals.MarginPercent);
        Assert.Equal(4_200m, r.Totals.FuelCost);
        Assert.Equal(40m, r.Totals.FuelLitres);
        Assert.Equal(4_200m, r.Categories.Single(c => c.Category == ExpenseCategories.Fuel).Amount);
        Assert.Equal(76.4m, r.Categories.Single(c => c.Category == ExpenseCategories.Fuel).SharePercent);
    }

    [Fact]
    public void Margin_is_empty_without_revenue_instead_of_dividing_by_zero()
    {
        var r = FinanceCalculator.Build(From, To, Buses, [], [Exp(BusA, ExpenseCategories.Maintenance, 2_000, new(2026, 11, 10))]);
        Assert.Null(r.Totals.MarginPercent);
        Assert.Equal(-2_000m, r.Totals.Profit);
        Assert.Null(r.Insights.MostProfitableBus);
    }

    [Fact]
    public void Bus_rows_group_categories_and_name_the_costliest_and_most_profitable_bus()
    {
        var entries = new List<FinanceEntry>
        {
            Rev(BusA, 20_000, new(2026, 11, 5)), Fuel(BusA, 5_000, new(2026, 11, 5)),
            Exp(BusA, ExpenseCategories.Driver, 800, new(2026, 11, 5)), Exp(BusA, ExpenseCategories.Helper, 400, new(2026, 11, 5)),
            Exp(BusA, ExpenseCategories.Parking, 100, new(2026, 11, 5)),
            Rev(BusB, 9_000, new(2026, 11, 5)), Exp(BusB, ExpenseCategories.Maintenance, 12_000, new(2026, 11, 6)),
        };
        var r = FinanceCalculator.Build(From, To, Buses, [], entries);
        var a = r.Buses.Single(b => b.BusId == BusA);
        Assert.Equal((5_000m, 1_200m, 0m, 100m, 6_300m, 13_700m), (a.Fuel, a.Crew, a.Maintenance, a.Other, a.Expenses, a.Profit));
        Assert.Equal(BusB, r.Insights.HighestExpenseBus!.Id);
        Assert.Equal(BusA, r.Insights.MostProfitableBus!.Id);
        Assert.Equal(BusA, r.Buses[0].BusId);
    }

    [Fact]
    public void Trip_and_route_rows_count_only_records_linked_to_the_trip()
    {
        var t1 = new FinanceTrip(Guid.NewGuid(), "SCH-1", BusA, RouteX, "Route X", new(2026, 11, 7), DriverTripStatus.Completed);
        var t2 = new FinanceTrip(Guid.NewGuid(), "SCH-2", BusB, RouteY, "Route Y", new(2026, 11, 8), DriverTripStatus.Completed);
        var entries = new List<FinanceEntry>
        {
            Rev(BusA, 3_000, new(2026, 11, 7), t1.Id), Fuel(BusA, 1_000, new(2026, 11, 7), trip: t1.Id),
            Exp(BusA, ExpenseCategories.Toll, 200, new(2026, 11, 8), t1.Id),
            Rev(BusB, 2_000, new(2026, 11, 8), t2.Id), Exp(BusB, ExpenseCategories.Food, 1_900, new(2026, 11, 8), t2.Id),
            Exp(BusA, ExpenseCategories.Maintenance, 5_000, new(2026, 11, 9)),
        };
        var r = FinanceCalculator.Build(From, To, Buses, [t1, t2], entries);

        var trip1 = r.Trips.Single(t => t.TripId == t1.Id);
        Assert.Equal((3_000m, 1_200m, 1_800m), (trip1.Revenue, trip1.Expenses, trip1.Profit));
        Assert.Equal(RouteX, r.Insights.MostProfitableRoute!.Id);
        Assert.Equal(2, r.Totals.Trips);
        Assert.Equal(5_000m, r.UnlinkedExpenses);
        Assert.Equal(1, r.Buses.Single(b => b.BusId == BusA).Trips);
    }

    [Fact]
    public void Months_cover_at_least_six_months_and_sum_each_month()
    {
        var entries = new List<FinanceEntry> { Rev(BusA, 1_000, new(2026, 9, 15)), Fuel(BusA, 400, new(2026, 9, 20)), Rev(BusA, 700, new(2026, 11, 2)) };
        var r = FinanceCalculator.Build(From, To, Buses, [], entries);

        Assert.Equal(6, r.Months.Count);
        Assert.Equal("2026-06", r.Months[0].Month);
        Assert.Equal("2026-11", r.Months[^1].Month);
        var september = r.Months.Single(m => m.Month == "2026-09");
        Assert.Equal((1_000m, 400m, 600m, 40m), (september.Revenue, september.Expenses, september.Profit, september.FuelLitres));
        Assert.Equal(400m, r.Fuel.Single(f => f.BusId == BusA).Months.Single(m => m.Month == "2026-09").Cost);
    }

    [Fact]
    public void A_fuel_purchase_far_above_the_bus_usual_is_flagged_once_there_is_enough_history()
    {
        var history = new List<FinanceEntry> { Fuel(BusA, 4_000, new(2026, 10, 1)), Fuel(BusA, 4_200, new(2026, 10, 8)), Fuel(BusA, 4_100, new(2026, 10, 15)) };
        var spike = Fuel(BusA, 9_000, new(2026, 11, 3));
        var normal = Fuel(BusA, 4_300, new(2026, 11, 10));
        var r = FinanceCalculator.Build(From, To, Buses, [], [.. history, spike, normal]);

        var alert = Assert.Single(r.Anomalies, a => a.Kind == FinanceAnomalyKinds.FuelSpike);
        Assert.Equal(spike.RecordId, alert.RecordId);
        Assert.Equal(4_100m, alert.Usual);

        // With only two earlier purchases there is no "usual" yet.
        var few = FinanceCalculator.Build(From, To, Buses, [], [history[0], history[1], spike]);
        Assert.DoesNotContain(few.Anomalies, a => a.Kind == FinanceAnomalyKinds.FuelSpike);
    }

    [Fact]
    public void Unusually_high_maintenance_and_a_costly_period_are_flagged()
    {
        var entries = new List<FinanceEntry>
        {
            Exp(BusB, ExpenseCategories.Maintenance, 1_000, new(2026, 8, 5)), Exp(BusB, ExpenseCategories.Maintenance, 1_200, new(2026, 9, 5)),
            Exp(BusB, ExpenseCategories.Maintenance, 800, new(2026, 10, 5)), Exp(BusB, ExpenseCategories.Maintenance, 15_000, new(2026, 11, 5)),
        };
        var r = FinanceCalculator.Build(From, To, Buses, [], entries);
        Assert.Contains(r.Anomalies, a => a.Kind == FinanceAnomalyKinds.ExpenseSpike && a.BusId == BusB && a.Amount == 15_000m);
        Assert.Contains(r.Anomalies, a => a.Kind == FinanceAnomalyKinds.PeriodSpike && a.BusId == BusB);
        Assert.DoesNotContain(r.Anomalies, a => a.BusId == BusA);
    }

    [Fact]
    public void Csv_cells_are_quoted_and_formula_like_text_is_neutralised()
    {
        var bytes = FinanceCsv.Encode([["=SUM(A1)", "a,b", 1234.5m, null]]);
        var text = System.Text.Encoding.UTF8.GetString(bytes).TrimStart('﻿');
        Assert.Equal("'=SUM(A1),\"a,b\",1234.50,\r\n", text);
    }
}

// The finance API against a real database: owner isolation, trip links, duplicates and revenue from bookings.
[Collection(ServerCollection.Name)]
public class FinanceFlowTests(TestServerFixture server)
{
    private void RequireServer() => Skip.If(server.Factory is null, server.SkipReason);

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private static string Today => FinanceService.Today(DateTime.UtcNow).ToString("yyyy-MM-dd");

    private async Task<(Guid BusId, HttpClient Client)> OwnerWithBusAsync(Guid? driverId = null)
    {
        await using var scope = server.Scope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tokens = scope.ServiceProvider.GetRequiredService<JwtTokenService>();
        var id = Guid.NewGuid().ToString("N");
        var user = new User { Name = "Owner", Email = $"{id}@owner.test", FriendCode = id[..5].ToUpperInvariant(), PasswordHash = "x", Role = UserRoles.BusOwner };
        var owner = new TransportOwner
        {
            User = user, OrganizationName = $"Money {id[..6]}", OrganizationType = TransportOrganizationTypes.Individual, OfficeAddress = "Motijheel",
            NidNumberHash = id, NidNumberEncrypted = "x", VerificationStatus = TransportOwnerStatus.Approved,
        };
        var bus = new OwnerBus
        {
            TransportOwner = owner, RegistrationNumber = $"Dhaka Metro-Ba {id[..8]}", RegistrationKey = $"DHAKAMETROBA{id[..10].ToUpperInvariant()}",
            Model = "Ashok Leyland", Capacity = 40, ImageStorageKey = "x", ImageContentType = "image/png",
            AssignedDriverId = driverId, DriverLinkStatus = driverId is null ? null : OwnerBusDriverLinkStatus.Accepted,
            DriverLinkAcceptedAt = driverId is null ? null : DateTime.UtcNow.AddDays(-2),
        };
        var session = new UserSession { User = user, CreatedAt = DateTime.UtcNow, ExpiresAt = tokens.NewExpiry() };
        db.AddRange(user, owner, bus, session);
        await db.SaveChangesAsync();
        return (bus.Id, server.ClientFor(tokens.CreateToken(user, session)));
    }

    // A driver with a completed trip today, and the client signed in as that driver.
    private async Task<(Guid DriverId, Guid TripId, Guid RouteId, HttpClient Client)> DriverWithTripAsync()
    {
        await using var scope = server.Scope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tokens = scope.ServiceProvider.GetRequiredService<JwtTokenService>();
        var id = Guid.NewGuid().ToString("N");
        var user = new User { Name = "Money Driver", Email = $"{id}@driver.test", FriendCode = id[..5].ToUpperInvariant(), PasswordHash = "x", Role = UserRoles.Driver };
        var route = await db.Buses.OrderBy(b => b.RouteNumber).FirstAsync();
        var now = DateTime.UtcNow;
        var trip = new DriverTrip
        {
            Id = Guid.NewGuid(), Driver = user, BusId = route.Id, ScheduleDate = FinanceService.Today(now), TripNumber = 1, StartStop = "A", EndStop = "B",
            ScheduledDeparture = now.AddHours(-2), ScheduledArrival = now.AddHours(-1), ActualDeparture = now.AddHours(-2), ActualArrival = now.AddMinutes(-50),
            Status = DriverTripStatus.Completed,
        };
        var session = new UserSession { User = user, CreatedAt = now, ExpiresAt = tokens.NewExpiry() };
        db.AddRange(user, trip, session);
        await db.SaveChangesAsync();
        return (user.Id, trip.Id, route.Id, server.ClientFor(tokens.CreateToken(user, session)));
    }

    private static object FuelBody(Guid busId, Guid? tripId = null, decimal quantity = 40, decimal price = 105, bool allowDuplicate = false) => new
    {
        busId, tripId, fuelType = "DIESEL", unit = "LITRE", quantity, unitPrice = price, purchasedAt = $"{Today}T00:05",
        stationName = "Meghna Filling Station", notes = "Full tank", allowDuplicate,
    };

    [SkippableFact]
    public async Task Owner_adds_edits_and_deletes_fuel_and_the_server_works_out_the_total()
    {
        RequireServer();
        var (busId, owner) = await OwnerWithBusAsync();

        var added = await owner.PostAsJsonAsync("/api/finance/fuel", FuelBody(busId));
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        var fuel = (await JsonOf(added)).GetProperty("data");
        Assert.Equal(4200m, fuel.GetProperty("totalAmount").GetDecimal());
        var id = fuel.GetProperty("id").GetString();

        // The same purchase again looks like a duplicate, unless the owner confirms it.
        Assert.Equal(HttpStatusCode.Conflict, (await owner.PostAsJsonAsync("/api/finance/fuel", FuelBody(busId))).StatusCode);

        var edited = await owner.PutAsJsonAsync($"/api/finance/fuel/{id}", FuelBody(busId, quantity: 50, price: 110));
        Assert.Equal(HttpStatusCode.OK, edited.StatusCode);
        Assert.Equal(5500m, (await JsonOf(edited)).GetProperty("data").GetProperty("totalAmount").GetDecimal());

        var list = await JsonOf(await owner.GetAsync($"/api/finance/fuel?busId={busId}"));
        Assert.Equal(1, list.GetProperty("total").GetInt32());
        Assert.Equal(5500m, list.GetProperty("sum").GetDecimal());

        Assert.Equal(HttpStatusCode.OK, (await owner.DeleteAsync($"/api/finance/fuel/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await owner.GetAsync($"/api/finance/fuel/{id}")).StatusCode);
    }

    [SkippableFact]
    public async Task Expenses_link_only_to_trips_the_bus_driver_drove_and_fuel_is_never_a_trip_expense()
    {
        RequireServer();
        var (driverId, tripId, _, _) = await DriverWithTripAsync();
        var (_, otherTrip, _, _) = await DriverWithTripAsync();
        var (busId, owner) = await OwnerWithBusAsync(driverId);

        var trips = await JsonOf(await owner.GetAsync($"/api/finance/buses/{busId}/trips"));
        Assert.Contains(trips.GetProperty("data").EnumerateArray(), t => t.GetProperty("id").GetGuid() == tripId);
        Assert.DoesNotContain(trips.GetProperty("data").EnumerateArray(), t => t.GetProperty("id").GetGuid() == otherTrip);

        var toll = new { busId, tripId, category = "TOLL", amount = 450, spentOn = Today, description = "Meghna bridge" };
        var added = await owner.PostAsJsonAsync("/api/finance/expenses", toll);
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        Assert.Equal(tripId, (await JsonOf(added)).GetProperty("data").GetProperty("tripId").GetGuid());

        Assert.Equal(HttpStatusCode.NotFound, (await owner.PostAsJsonAsync("/api/finance/expenses", toll with { tripId = otherTrip })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest, (await owner.PostAsJsonAsync("/api/finance/expenses", toll with { category = "FUEL" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync("/api/finance/fuel", FuelBody(busId, tripId))).StatusCode);

        var breakdown = (await JsonOf(await owner.GetAsync($"/api/finance/trips/{tripId}"))).GetProperty("data");
        Assert.Equal(4650m, breakdown.GetProperty("totalExpenses").GetDecimal());
    }

    [SkippableFact]
    public async Task Revenue_counts_paid_completed_bookings_and_manual_entries_but_not_cancelled_or_unpaid_ones()
    {
        RequireServer();
        var (driverId, tripId, routeId, _) = await DriverWithTripAsync();
        var (busId, owner) = await OwnerWithBusAsync(driverId);
        await using (var scope = server.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var vehicle = new IndividualBus { BusId = routeId, BusCode = "FIN-" + Guid.NewGuid().ToString("N")[..8], TotalPassengerCapacity = 40 };
            db.IndividualBuses.Add(vehicle);
            var passenger = new User { Name = "P", Email = $"{Guid.NewGuid():N}@p.test", FriendCode = Guid.NewGuid().ToString("N")[..5].ToUpperInvariant(), PasswordHash = "x" };
            db.Users.Add(passenger);
            var boarded = DateTime.UtcNow.AddMinutes(-100);
            BusBooking Booking(decimal fare, string status, string payment) => new()
            {
                Code = "SD-" + Guid.NewGuid().ToString("N")[..10], Passenger = passenger, IndividualBus = vehicle, BusId = routeId, DriverId = driverId,
                PickupName = "A", PickupOrder = 0, DestinationName = "B", DestinationOrder = 3, Fare = fare, Status = status, PaymentStatus = payment, BoardedAt = boarded,
                CompletedAt = status == BookingStatus.Completed ? DateTime.UtcNow.AddMinutes(-55) : null, ExpiresAt = DateTime.UtcNow,
            };
            db.BusBookings.AddRange(Booking(60, BookingStatus.Completed, BookingPaymentStatus.Paid), Booking(45, BookingStatus.Completed, BookingPaymentStatus.Paid),
                Booking(500, BookingStatus.Cancelled, BookingPaymentStatus.Paid), Booking(700, BookingStatus.Completed, BookingPaymentStatus.Pending));
            await db.SaveChangesAsync();
        }
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync("/api/finance/revenue",
            new { busId, tripId, source = "TICKET_CASH", amount = 3000, receivedOn = Today, description = "Conductor's cash" })).StatusCode);
        Assert.Equal(HttpStatusCode.Created, (await owner.PostAsJsonAsync("/api/finance/fuel", FuelBody(busId, tripId))).StatusCode);

        var summary = (await JsonOf(await owner.GetAsync($"/api/finance/summary?from={Today}&to={Today}"))).GetProperty("data");
        var totals = summary.GetProperty("totals");
        Assert.Equal(105m, totals.GetProperty("appRevenue").GetDecimal());
        Assert.Equal(3105m, totals.GetProperty("revenue").GetDecimal());
        Assert.Equal(4200m, totals.GetProperty("expenses").GetDecimal());
        Assert.Equal(-1095m, totals.GetProperty("profit").GetDecimal());
        var trip = summary.GetProperty("trips").EnumerateArray().Single(t => t.GetProperty("tripId").GetGuid() == tripId);
        Assert.Equal(3105m, trip.GetProperty("revenue").GetDecimal());

        var csv = await owner.GetStringAsync($"/api/finance/export?kind=buses&from={Today}&to={Today}");
        Assert.Contains("3105.00", csv);
        Assert.Contains("4200.00", csv);
    }

    [SkippableFact]
    public async Task Another_company_drivers_and_commuters_cannot_reach_an_owner_s_money()
    {
        RequireServer();
        var (busId, owner) = await OwnerWithBusAsync();
        var (otherBus, other) = await OwnerWithBusAsync();
        var (_, _, _, driver) = await DriverWithTripAsync();
        var id = (await JsonOf(await owner.PostAsJsonAsync("/api/finance/fuel", FuelBody(busId)))).GetProperty("data").GetProperty("id").GetString();

        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/finance/fuel/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync($"/api/finance/fuel/{id}", FuelBody(otherBus))).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync($"/api/finance/fuel/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PostAsJsonAsync("/api/finance/fuel", FuelBody(busId))).StatusCode);
        Assert.Equal(0, (await JsonOf(await other.GetAsync("/api/finance/fuel"))).GetProperty("total").GetInt32());
        Assert.Equal(0m, (await JsonOf(await other.GetAsync("/api/finance/summary"))).GetProperty("data").GetProperty("totals").GetProperty("expenses").GetDecimal());
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"/api/finance/summary?busId={busId}")).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await driver.GetAsync("/api/finance/summary")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await server.ClientFor(null).GetAsync("/api/finance/fuel")).StatusCode);
    }
}
