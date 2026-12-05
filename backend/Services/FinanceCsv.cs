using System.Globalization;
using System.Text;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Services;

// The money report as CSV files that open in Excel or Google Sheets: UTF-8 with a byte-order mark (so ৳ and Bangla
// names show correctly), comma separated, amounts as plain numbers with two decimals. A cell that starts like a
// formula is prefixed with ' so a spreadsheet never runs it.
public static class FinanceCsv
{
    public static readonly string[] Kinds = ["summary", "buses", "trips", "routes", "categories", "months", "fuel", "expenses", "revenue"];

    public static byte[] Encode(IEnumerable<IEnumerable<object?>> rows)
    {
        var text = new StringBuilder();
        foreach (var row in rows)
        {
            text.AppendJoin(',', row.Select(Cell)).Append("\r\n");
        }
        return [.. Encoding.UTF8.GetPreamble(), .. Encoding.UTF8.GetBytes(text.ToString())];
    }

    private static string Cell(object? value)
    {
        var text = value switch
        {
            null => "",
            decimal d => d.ToString("0.00", CultureInfo.InvariantCulture),
            double d => d.ToString("0.##", CultureInfo.InvariantCulture),
            DateOnly d => d.ToString("yyyy-MM-dd"),
            DateTime d => DhakaTime.Format(d),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? "",
        };
        if (text.Length > 0 && "=+-@\t\r".Contains(text[0]) && value is string) text = "'" + text;
        return text.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{text.Replace("\"", "\"\"")}\"" : text;
    }

    public static IEnumerable<object?[]> Report(string kind, FinanceReport r)
    {
        switch (kind)
        {
            case "summary":
                yield return ["SmartCommute financial report", $"{r.From:yyyy-MM-dd} to {r.To:yyyy-MM-dd}"];
                yield return [];
                yield return ["Total revenue (BDT)", r.Totals.Revenue];
                yield return ["  from app bookings", r.Totals.AppRevenue];
                yield return ["  entered by hand", r.Totals.ManualRevenue];
                yield return ["Total expenses (BDT)", r.Totals.Expenses];
                yield return ["Net profit / loss (BDT)", r.Totals.Profit];
                yield return ["Profit margin (%)", r.Totals.MarginPercent?.ToString("0.0", CultureInfo.InvariantCulture) ?? "n/a (no revenue)"];
                yield return ["Fuel cost (BDT)", r.Totals.FuelCost];
                yield return ["Fuel (litres)", r.Totals.FuelLitres];
                yield return ["Fuel (cubic metres)", r.Totals.FuelCubicMetres];
                yield return ["Completed trips", r.Totals.Trips];
                yield return [];
                yield return ["Expense category", "Amount (BDT)", "Share (%)"];
                foreach (var c in r.Categories) yield return [c.Category, c.Amount, c.SharePercent];
                yield return [];
                foreach (var row in Report("buses", r)) yield return row;
                break;
            case "buses":
                yield return ["Bus", "Completed trips", "Revenue", "Fuel", "Driver & helper", "Maintenance", "Other", "Total expenses", "Net profit/loss", "Margin (%)"];
                foreach (var b in r.Buses) yield return [b.RegistrationNumber, b.Trips, b.Revenue, b.Fuel, b.Crew, b.Maintenance, b.Other, b.Expenses, b.Profit, b.MarginPercent];
                break;
            case "trips":
                yield return ["Trip", "Bus", "Route", "Date", "Status", "Revenue", "Expenses", "Net profit/loss"];
                foreach (var t in r.Trips) yield return [t.Code, t.RegistrationNumber, t.Route, t.Date, t.Status, t.Revenue, t.Expenses, t.Profit];
                break;
            case "routes":
                yield return ["Route", "Trips", "Revenue", "Expenses", "Net profit/loss"];
                foreach (var x in r.Routes) yield return [x.Route, x.Trips, x.Revenue, x.Expenses, x.Profit];
                break;
            case "categories":
                yield return ["Expense category", "Amount (BDT)", "Share (%)"];
                foreach (var c in r.Categories) yield return [c.Category, c.Amount, c.SharePercent];
                break;
            case "months":
                yield return ["Month", "Revenue", "Expenses", "Net profit/loss", "Fuel cost", "Fuel (litres)", "Fuel (cubic metres)"];
                foreach (var m in r.Months) yield return [m.Month, m.Revenue, m.Expenses, m.Profit, m.FuelCost, m.FuelLitres, m.FuelCubicMetres];
                break;
        }
    }

    public static IEnumerable<object?[]> Fuel(IEnumerable<FuelExpenseView> rows)
    {
        yield return ["Date", "Time", "Bus", "Trip", "Fuel type", "Quantity", "Unit", "Unit price", "Total cost", "Fuel station", "Notes"];
        foreach (var f in rows)
            yield return [f.Date, DhakaTime.Clock(f.PurchasedAt), f.RegistrationNumber, f.TripCode, f.FuelType, f.Quantity, f.Unit, f.UnitPrice, f.TotalAmount, f.StationName, f.Notes];
    }

    public static IEnumerable<object?[]> Expenses(IEnumerable<OperatingExpenseView> rows)
    {
        yield return ["Date", "Bus", "Trip", "Route", "Category", "Amount", "Description"];
        foreach (var e in rows) yield return [e.SpentOn, e.RegistrationNumber, e.TripCode, e.Route, e.Category, e.Amount, e.Description];
    }

    public static IEnumerable<object?[]> Revenue(IEnumerable<RevenueEntryView> rows)
    {
        yield return ["Date", "Bus", "Trip", "Route", "Source", "Amount", "Description"];
        foreach (var x in rows) yield return [x.ReceivedOn, x.RegistrationNumber, x.TripCode, x.Route, x.Source, x.Amount, x.Description];
    }
}
