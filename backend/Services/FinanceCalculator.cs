using SmartCommute.Server.Models;

namespace SmartCommute.Server.Services;

// The money side of a bus owner's fleet, worked out from plain records so it can be tested without a database.
//
//   Revenue  = paid, completed app bookings on the owner's buses + money the owner entered by hand (cash fares,
//              contracts). Cancelled, rejected, expired and unpaid bookings never count.
//   Expenses = fuel purchases + operating expenses (crew, toll, maintenance, parking, food, other).
//   Profit   = Revenue − Expenses.   Margin % = Profit ÷ Revenue × 100, or none when there is no revenue.
//
// Each record is counted once: by its day (Dhaka time) for date ranges and months, by its bus, and by its trip only
// when it was linked to one. A route's figures are the sums of its trips, so unlinked records are not in them.

public static class FinanceKinds
{
    public const string Revenue = "REVENUE";
    public const string Expense = "EXPENSE";
}

// One amount of money. Category: an ExpenseCategories value for expenses, a RevenueSources value for revenue.
public record FinanceEntry(string Kind, string Category, Guid BusId, Guid? TripId, DateOnly Date, decimal Amount,
    Guid? RecordId = null, decimal? FuelQuantity = null, string? FuelUnit = null);

public record FinanceBus(Guid Id, string RegistrationNumber);

// A trip driven on one of the owner's buses. RouteId/RouteName: the public route (Bus) it ran on.
public record FinanceTrip(Guid Id, string Code, Guid BusId, Guid RouteId, string RouteName, DateOnly Date, string Status);

public record FinanceTotals(decimal Revenue, decimal AppRevenue, decimal ManualRevenue, decimal Expenses, decimal Profit,
    decimal? MarginPercent, decimal FuelCost, decimal FuelLitres, decimal FuelCubicMetres, int Trips);

public record CategoryAmount(string Category, decimal Amount, decimal SharePercent);

public record BusFinance(Guid BusId, string RegistrationNumber, int Trips, decimal Revenue, decimal Fuel, decimal Crew,
    decimal Maintenance, decimal Other, decimal Expenses, decimal Profit, decimal? MarginPercent);

public record TripFinance(Guid TripId, string Code, Guid BusId, string RegistrationNumber, string Route, DateOnly Date,
    string Status, decimal Revenue, decimal Expenses, decimal Profit);

public record RouteFinance(Guid RouteId, string Route, int Trips, decimal Revenue, decimal Expenses, decimal Profit);

public record MonthFinance(string Month, decimal Revenue, decimal Expenses, decimal Profit, decimal FuelCost, decimal FuelLitres, decimal FuelCubicMetres);

public record FuelMonth(string Month, decimal Litres, decimal CubicMetres, decimal Cost);

public record FuelBusFinance(Guid BusId, string RegistrationNumber, int Purchases, decimal Litres, decimal CubicMetres, decimal Cost,
    int Trips, decimal? CostPerTrip, List<FuelMonth> Months);

public record FinanceInsight(Guid Id, string Name, decimal Amount);

public record FinanceInsights(FinanceInsight? HighestExpenseBus, FinanceInsight? MostProfitableBus, FinanceInsight? MostProfitableRoute);

// Something worth a look, never a verdict. Usual: the bus's usual amount it was compared with.
public record FinanceAnomaly(string Kind, Guid BusId, string RegistrationNumber, string Category, DateOnly Date, decimal Amount,
    decimal Usual, decimal Ratio, Guid? RecordId);

public record FinanceReport(DateOnly From, DateOnly To, FinanceTotals Totals, List<CategoryAmount> Categories, List<BusFinance> Buses,
    List<TripFinance> Trips, List<RouteFinance> Routes, List<MonthFinance> Months, List<FuelBusFinance> Fuel,
    FinanceInsights Insights, List<FinanceAnomaly> Anomalies, decimal UnlinkedExpenses, decimal UnlinkedRevenue);

public static class FinanceAnomalyKinds
{
    // A fuel purchase well above this bus's usual purchase.
    public const string FuelSpike = "FUEL_SPIKE";
    // An expense well above this bus's usual expense of the same kind.
    public const string ExpenseSpike = "EXPENSE_SPIKE";
    // This bus spent much more in the chosen period than in the periods before it.
    public const string PeriodSpike = "PERIOD_SPIKE";
}

public static class FinanceCalculator
{
    // How far above usual counts as unusual, and the least extra money worth mentioning.
    public const decimal FuelSpikeRatio = 1.5m;
    public const decimal FuelSpikeMinExtra = 500m;
    public const decimal ExpenseSpikeRatio = 2.5m;
    public const decimal ExpenseSpikeMinExtra = 1000m;
    public const decimal PeriodSpikeRatio = 1.5m;
    public const decimal PeriodSpikeMinExtra = 2000m;
    // A bus needs this many earlier records of the same kind before one can look unusual.
    public const int MinHistory = 3;
    public const int MaxAnomalies = 20;
    // The revenue/expense chart always shows at least this many months, ending with the last month of the range.
    public const int MinChartMonths = 6;

    // The earliest day Build needs records from, for the chart and the unusual-expense checks.
    public static DateOnly HistoryStart(DateOnly from, DateOnly to)
    {
        var length = to.DayNumber - from.DayNumber + 1;
        var periods = from.AddDays(-3 * length);
        var chart = new DateOnly(to.Year, to.Month, 1).AddMonths(-(MinChartMonths - 1));
        var baseline = from.AddMonths(-6);
        return new[] { periods, chart, baseline, from }.Min();
    }

    public static decimal? Margin(decimal revenue, decimal profit) => revenue == 0 ? null : Math.Round(profit / revenue * 100m, 1);

    // entries: every record of the owner's buses from HistoryStart(from, to) to `to` (more is fine). trips: the trips of
    // the owner's buses that entries point at or that took place in the range.
    public static FinanceReport Build(DateOnly from, DateOnly to, IReadOnlyList<FinanceBus> buses, IReadOnlyList<FinanceTrip> trips,
        IReadOnlyList<FinanceEntry> entries)
    {
        var inRange = entries.Where(e => e.Date >= from && e.Date <= to).ToList();
        var busName = buses.ToDictionary(b => b.Id, b => b.RegistrationNumber);
        var tripById = trips.GroupBy(t => t.Id).ToDictionary(g => g.Key, g => g.First());
        var completedTrips = trips.Where(t => t.Status == DriverTripStatus.Completed && t.Date >= from && t.Date <= to).ToList();

        static decimal Sum(IEnumerable<FinanceEntry> list) => list.Sum(e => e.Amount);
        static bool IsRevenue(FinanceEntry e) => e.Kind == FinanceKinds.Revenue;
        static bool IsExpense(FinanceEntry e) => e.Kind == FinanceKinds.Expense;
        static bool IsFuel(FinanceEntry e) => e.Kind == FinanceKinds.Expense && e.Category == ExpenseCategories.Fuel;
        static decimal Quantity(IEnumerable<FinanceEntry> list, string unit) => list.Where(e => IsFuel(e) && e.FuelUnit == unit).Sum(e => e.FuelQuantity ?? 0);

        // ---- Totals ----
        var revenue = Sum(inRange.Where(IsRevenue));
        var appRevenue = Sum(inRange.Where(e => IsRevenue(e) && e.Category == RevenueSources.App));
        var expenses = Sum(inRange.Where(IsExpense));
        var totals = new FinanceTotals(revenue, appRevenue, revenue - appRevenue, expenses, revenue - expenses, Margin(revenue, revenue - expenses),
            Sum(inRange.Where(IsFuel)), Quantity(inRange, FuelUnits.Litre), Quantity(inRange, FuelUnits.CubicMetre), completedTrips.Count);

        // ---- By category (every category, so the breakdown keeps its order and zeros show) ----
        var categories = ExpenseCategories.All
            .Select(c => (Category: c, Amount: Sum(inRange.Where(e => IsExpense(e) && e.Category == c))))
            .Select(x => new CategoryAmount(x.Category, x.Amount, expenses == 0 ? 0 : Math.Round(x.Amount / expenses * 100m, 1)))
            .ToList();

        // ---- By bus ----
        var busRows = buses.Select(b =>
        {
            var mine = inRange.Where(e => e.BusId == b.Id).ToList();
            var rev = Sum(mine.Where(IsRevenue));
            var exp = Sum(mine.Where(IsExpense));
            decimal Cat(params string[] list) => Sum(mine.Where(e => IsExpense(e) && list.Contains(e.Category)));
            return new BusFinance(b.Id, b.RegistrationNumber, completedTrips.Count(t => t.BusId == b.Id), rev,
                Cat(ExpenseCategories.Fuel), Cat(ExpenseCategories.Driver, ExpenseCategories.Helper), Cat(ExpenseCategories.Maintenance),
                Cat(ExpenseCategories.Toll, ExpenseCategories.Parking, ExpenseCategories.Food, ExpenseCategories.Other), exp, rev - exp, Margin(rev, rev - exp));
        }).OrderByDescending(b => b.Profit).ThenBy(b => b.RegistrationNumber).ToList();

        // ---- By trip: trips in the range, plus earlier trips that records in the range were linked to ----
        var tripIds = inRange.Where(e => e.TripId is not null).Select(e => e.TripId!.Value)
            .Concat(completedTrips.Select(t => t.Id)).Distinct().Where(tripById.ContainsKey).ToList();
        var tripRows = tripIds.Select(id =>
        {
            var trip = tripById[id];
            var mine = inRange.Where(e => e.TripId == id).ToList();
            var rev = Sum(mine.Where(IsRevenue));
            var exp = Sum(mine.Where(IsExpense));
            return new TripFinance(trip.Id, trip.Code, trip.BusId, busName.GetValueOrDefault(trip.BusId, ""), trip.RouteName, trip.Date, trip.Status, rev, exp, rev - exp);
        }).OrderByDescending(t => t.Date).ThenBy(t => t.Code).ToList();

        // ---- By route: the sums of its trips ----
        var routeRows = tripRows.GroupBy(t => tripById[t.TripId].RouteId)
            .Select(g => new RouteFinance(g.Key, tripById[g.First().TripId].RouteName, g.Count(), g.Sum(t => t.Revenue), g.Sum(t => t.Expenses), g.Sum(t => t.Profit)))
            .OrderByDescending(r => r.Profit).ToList();

        // ---- Months (the chart): the months of the range, at least MinChartMonths, ending with the range's last month ----
        var lastMonth = new DateOnly(to.Year, to.Month, 1);
        var firstMonth = new DateOnly(from.Year, from.Month, 1);
        if (firstMonth > lastMonth.AddMonths(-(MinChartMonths - 1))) firstMonth = lastMonth.AddMonths(-(MinChartMonths - 1));
        var months = new List<MonthFinance>();
        for (var m = firstMonth; m <= lastMonth; m = m.AddMonths(1))
        {
            var end = m.AddMonths(1).AddDays(-1);
            var mine = entries.Where(e => e.Date >= m && e.Date <= end).ToList();
            var rev = Sum(mine.Where(IsRevenue));
            var exp = Sum(mine.Where(IsExpense));
            months.Add(new MonthFinance(m.ToString("yyyy-MM"), rev, exp, rev - exp, Sum(mine.Where(IsFuel)),
                Quantity(mine, FuelUnits.Litre), Quantity(mine, FuelUnits.CubicMetre)));
        }

        // ---- Fuel per bus ----
        var fuelRows = buses.Select(b =>
        {
            var fuel = inRange.Where(e => e.BusId == b.Id && IsFuel(e)).ToList();
            var cost = Sum(fuel);
            var busTrips = completedTrips.Count(t => t.BusId == b.Id);
            var byMonth = months.Select(m =>
            {
                var start = DateOnly.ParseExact(m.Month + "-01", "yyyy-MM-dd");
                var list = entries.Where(e => e.BusId == b.Id && IsFuel(e) && e.Date >= start && e.Date < start.AddMonths(1)).ToList();
                return new FuelMonth(m.Month, Quantity(list, FuelUnits.Litre), Quantity(list, FuelUnits.CubicMetre), Sum(list));
            }).ToList();
            return new FuelBusFinance(b.Id, b.RegistrationNumber, fuel.Count, Quantity(fuel, FuelUnits.Litre), Quantity(fuel, FuelUnits.CubicMetre),
                cost, busTrips, busTrips == 0 ? null : Math.Round(cost / busTrips, 2), byMonth);
        }).OrderByDescending(f => f.Cost).ToList();

        // ---- Insights: only when there is something to compare ----
        var highestExpense = busRows.Where(b => b.Expenses > 0).OrderByDescending(b => b.Expenses).FirstOrDefault();
        var mostProfitable = busRows.Where(b => b.Revenue > 0).OrderByDescending(b => b.Profit).FirstOrDefault();
        var bestRoute = routeRows.Where(r => r.Revenue > 0).OrderByDescending(r => r.Profit).FirstOrDefault();
        var insights = new FinanceInsights(
            highestExpense is null ? null : new FinanceInsight(highestExpense.BusId, highestExpense.RegistrationNumber, highestExpense.Expenses),
            mostProfitable is null ? null : new FinanceInsight(mostProfitable.BusId, mostProfitable.RegistrationNumber, mostProfitable.Profit),
            bestRoute is null ? null : new FinanceInsight(bestRoute.RouteId, bestRoute.Route, bestRoute.Profit));

        return new FinanceReport(from, to, totals, categories, busRows, tripRows, routeRows, months, fuelRows, insights,
            Anomalies(from, to, busName, entries),
            Sum(inRange.Where(e => IsExpense(e) && e.TripId is null)), Sum(inRange.Where(e => IsRevenue(e) && e.TripId is null)));
    }

    public static List<FinanceAnomaly> Anomalies(DateOnly from, DateOnly to, IReadOnlyDictionary<Guid, string> busName, IReadOnlyList<FinanceEntry> entries)
    {
        var found = new List<FinanceAnomaly>();
        var expenses = entries.Where(e => e.Kind == FinanceKinds.Expense && busName.ContainsKey(e.BusId)).OrderBy(e => e.Date).ToList();

        foreach (var e in expenses.Where(e => e.Date >= from && e.Date <= to))
        {
            // Earlier records of the same bus and kind (fuel: same unit, so litres and m³ are never mixed).
            var earlier = expenses.Where(p => p.BusId == e.BusId && p.Category == e.Category && p.RecordId != e.RecordId && p.Date < e.Date
                && (e.Category != ExpenseCategories.Fuel || p.FuelUnit == e.FuelUnit)).Select(p => p.Amount).ToList();
            if (earlier.Count < MinHistory) continue;
            var fuel = e.Category == ExpenseCategories.Fuel;
            var usual = fuel ? Median(earlier) : Math.Round(earlier.Average(), 2);
            var (ratio, extra) = fuel ? (FuelSpikeRatio, FuelSpikeMinExtra) : (ExpenseSpikeRatio, ExpenseSpikeMinExtra);
            if (usual > 0 && e.Amount >= usual * ratio && e.Amount - usual >= extra)
            {
                found.Add(new FinanceAnomaly(fuel ? FinanceAnomalyKinds.FuelSpike : FinanceAnomalyKinds.ExpenseSpike, e.BusId, busName[e.BusId],
                    e.Category, e.Date, e.Amount, usual, Math.Round(e.Amount / usual, 1), e.RecordId));
            }
        }

        // The chosen period against the three periods of the same length before it.
        var length = to.DayNumber - from.DayNumber + 1;
        foreach (var bus in busName)
        {
            decimal Spent(DateOnly start, DateOnly end) => expenses.Where(e => e.BusId == bus.Key && e.Date >= start && e.Date <= end).Sum(e => e.Amount);
            var now = Spent(from, to);
            var before = Enumerable.Range(1, 3).Select(i => Spent(from.AddDays(-length * i), to.AddDays(-length * i))).ToList();
            if (before.Count(v => v > 0) < 2) continue;
            var usual = Math.Round(before.Average(), 2);
            if (usual > 0 && now >= usual * PeriodSpikeRatio && now - usual >= PeriodSpikeMinExtra)
            {
                found.Add(new FinanceAnomaly(FinanceAnomalyKinds.PeriodSpike, bus.Key, bus.Value, "ALL", to, now, usual, Math.Round(now / usual, 1), null));
            }
        }
        return found.OrderByDescending(a => a.Ratio).ThenByDescending(a => a.Amount).Take(MaxAnomalies).ToList();
    }

    private static decimal Median(List<decimal> values)
    {
        var sorted = values.OrderBy(v => v).ToList();
        var mid = sorted.Count / 2;
        return sorted.Count % 2 == 1 ? sorted[mid] : Math.Round((sorted[mid - 1] + sorted[mid]) / 2m, 2);
    }
}

// The checks every money record passes before it is saved. Each returns the message for the user, or null.
public static class FinanceRules
{
    public const decimal MaxQuantity = 2000m;
    public const decimal MaxUnitPrice = 10_000m;
    public const decimal MaxAmount = 10_000_000m;
    public const int MaxStation = 120;
    public const int MaxNote = 500;
    public const int MaxYearsBack = 5;

    public static decimal FuelTotal(decimal quantity, decimal unitPrice) => Math.Round(quantity * unitPrice, 2, MidpointRounding.AwayFromZero);

    public static string? Fuel(string? fuelType, string? unit, decimal quantity, decimal unitPrice, string? station, string? notes)
    {
        if (fuelType is null || !FuelTypes.All.Contains(fuelType)) return "Choose the fuel type.";
        if (unit is null || !FuelUnits.All.Contains(unit)) return "Choose the unit.";
        if (fuelType == FuelTypes.Cng && unit != FuelUnits.CubicMetre) return "CNG is measured in cubic metres (m³).";
        if (fuelType is FuelTypes.Diesel or FuelTypes.Petrol && unit != FuelUnits.Litre) return "Diesel and petrol are measured in litres.";
        if (quantity <= 0 || quantity > MaxQuantity) return $"Enter a quantity between 0.01 and {MaxQuantity:0}.";
        if (decimal.Round(quantity, 2) != quantity) return "Use at most two decimals for the quantity.";
        if (unitPrice <= 0 || unitPrice > MaxUnitPrice) return $"Enter a price per unit between ৳0.01 and ৳{MaxUnitPrice:0}.";
        if (decimal.Round(unitPrice, 2) != unitPrice) return "Use at most two decimals for the price.";
        if (string.IsNullOrWhiteSpace(station) || station.Trim().Length < 2) return "Enter the fuel station name.";
        if (station.Trim().Length > MaxStation) return $"Keep the station name within {MaxStation} characters.";
        return Note(notes);
    }

    public static string? Amount(decimal amount)
    {
        if (amount <= 0 || amount > MaxAmount) return "Enter an amount greater than ৳0.";
        return decimal.Round(amount, 2) != amount ? "Use at most two decimals for the amount." : null;
    }

    public static string? Note(string? text) => text is not null && text.Trim().Length > MaxNote ? $"Keep the note within {MaxNote} characters." : null;

    // A day of a record: not in the future (Dhaka time) and not more than MaxYearsBack years ago.
    public static string? Day(DateOnly day, DateOnly today)
    {
        if (day > today) return "The date cannot be in the future.";
        return day < today.AddYears(-MaxYearsBack) ? $"The date cannot be more than {MaxYearsBack} years ago." : null;
    }
}
