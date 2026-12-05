namespace SmartCommute.Server.Models;

// Fuel & expense management for a bus owner's own buses (OwnerBus). Every record belongs to one transport company
// (TransportOwnerId) and one of its buses; a trip (DriverTrip) is optional and only one the bus's linked driver drove.
//
// Fuel is kept in one place only: a fuel purchase is a FuelExpense, optionally linked to a trip. OperatingExpense has
// no fuel category, so the same purchase can never be counted twice. Money is decimal(12,2) throughout.

public static class FuelTypes
{
    public const string Diesel = "DIESEL";
    public const string Cng = "CNG";
    public const string Petrol = "PETROL";
    public const string Other = "OTHER";

    public static readonly string[] All = [Diesel, Cng, Petrol, Other];
}

public static class FuelUnits
{
    public const string Litre = "LITRE";
    public const string CubicMetre = "CUBIC_METRE";

    public static readonly string[] All = [Litre, CubicMetre];
}

public static class ExpenseCategories
{
    // Only in summaries: it comes from fuel_expenses.
    public const string Fuel = "FUEL";
    public const string Driver = "DRIVER";
    public const string Helper = "HELPER";
    public const string Toll = "TOLL";
    public const string Maintenance = "MAINTENANCE";
    public const string Parking = "PARKING";
    public const string Food = "FOOD";
    public const string Other = "OTHER";

    // What an operating expense may be filed under (fuel has its own form).
    public static readonly string[] Recordable = [Driver, Helper, Toll, Maintenance, Parking, Food, Other];
    public static readonly string[] All = [Fuel, .. Recordable];
}

public static class RevenueSources
{
    // Fares collected in cash on the bus, outside the app.
    public const string TicketCash = "TICKET_CASH";
    // A reserved trip or monthly contract (office, school, event).
    public const string Contract = "CONTRACT";
    public const string Other = "OTHER";
    // Only in summaries: paid, completed bookings made in the app.
    public const string App = "APP";

    public static readonly string[] Manual = [TicketCash, Contract, Other];
}

public class FuelExpense
{
    public Guid Id { get; set; }

    public Guid TransportOwnerId { get; set; }
    public TransportOwner? TransportOwner { get; set; }

    public Guid OwnerBusId { get; set; }
    public OwnerBus? OwnerBus { get; set; }

    public Guid? TripId { get; set; }
    public DriverTrip? Trip { get; set; }

    public string FuelType { get; set; } = FuelTypes.Diesel;
    public string Unit { get; set; } = FuelUnits.Litre;
    public decimal Quantity { get; set; }
    public decimal UnitPrice { get; set; }
    // Always Quantity × UnitPrice rounded to the poisha, worked out on the server.
    public decimal TotalAmount { get; set; }

    public DateTime PurchasedAt { get; set; }
    public string StationName { get; set; } = "";
    public string? Notes { get; set; }

    public string? ReceiptKey { get; set; }
    public string? ReceiptContentType { get; set; }

    public Guid CreatedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

public class OperatingExpense
{
    public Guid Id { get; set; }

    public Guid TransportOwnerId { get; set; }
    public TransportOwner? TransportOwner { get; set; }

    public Guid OwnerBusId { get; set; }
    public OwnerBus? OwnerBus { get; set; }

    public Guid? TripId { get; set; }
    public DriverTrip? Trip { get; set; }

    public string Category { get; set; } = ExpenseCategories.Other;
    public decimal Amount { get; set; }
    public DateOnly SpentOn { get; set; }
    public string? Description { get; set; }

    public string? ReceiptKey { get; set; }
    public string? ReceiptContentType { get; set; }

    public Guid CreatedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

// Money the owner received outside the app (cash fares, contracts). App bookings are never entered here: they are read
// from bus_bookings directly.
public class RevenueEntry
{
    public Guid Id { get; set; }

    public Guid TransportOwnerId { get; set; }
    public TransportOwner? TransportOwner { get; set; }

    public Guid OwnerBusId { get; set; }
    public OwnerBus? OwnerBus { get; set; }

    public Guid? TripId { get; set; }
    public DriverTrip? Trip { get; set; }

    public string Source { get; set; } = RevenueSources.TicketCash;
    public decimal Amount { get; set; }
    public DateOnly ReceivedOn { get; set; }
    public string? Description { get; set; }

    public Guid CreatedById { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
