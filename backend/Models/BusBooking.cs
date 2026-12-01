using System.ComponentModel.DataAnnotations;

namespace SmartCommute.Server.Models;

// On-demand bus pickup (Pathao-style): a passenger at a checkpoint (a stop on the route) asks one particular bus to
// pick them up there and take them to a later checkpoint on the same route. The bus's driver/conductor accepts or
// rejects; after boarding the passenger pays the conductor in cash, and the conductor marks it paid.
//
// Booking status and payment status are separate on purpose: a passenger can be BOARDED while the fare is still
// PENDING (on the bus, not paid yet).
public static class BookingStatus
{
    public const string Pending = "PENDING";       // waiting for the driver/conductor
    public const string Accepted = "ACCEPTED";     // the bus will stop at the pickup checkpoint; a seat is reserved
    public const string Boarded = "BOARDED";       // on the bus (reserved seat turned into an occupied seat)
    public const string Completed = "COMPLETED";   // dropped off at the destination
    public const string Rejected = "REJECTED";     // the driver/conductor said no
    public const string Cancelled = "CANCELLED";   // the passenger, or the crew after accepting, called it off
    public const string Expired = "EXPIRED";       // nobody answered in time, or the passenger never boarded

    // Bookings that still hold the passenger (one at a time) and, once accepted, a seat on the bus.
    public static readonly string[] Active = [Pending, Accepted, Boarded];
    public static readonly string[] All = [Pending, Accepted, Boarded, Completed, Rejected, Cancelled, Expired];
}

public static class BookingPaymentStatus
{
    public const string Pending = "PENDING";
    public const string Paid = "PAID";
}

public static class BookingPaymentMethod
{
    // Fares are paid to the conductor in cash inside the bus. There is no online payment.
    public const string Cash = "CASH";
}

public class BusBooking
{
    public Guid Id { get; set; }

    // The ID shown to the passenger and typed in by the conductor to verify them, e.g. "SD-2026-4K7Q2M".
    [MaxLength(20)]
    public string Code { get; set; } = "";

    public Guid PassengerId { get; set; }
    public User? Passenger { get; set; }

    // The vehicle asked to stop, and its route.
    public Guid IndividualBusId { get; set; }
    public IndividualBus? IndividualBus { get; set; }
    public Guid BusId { get; set; }
    public Bus? Bus { get; set; }

    // The driver assigned to the vehicle when the booking was made; only the vehicle's current driver may act on it.
    public Guid? DriverId { get; set; }

    // FORWARD: along the route's stops in stored order; RETURN: the other way.
    [MaxLength(10)]
    public string Direction { get; set; } = DriverTripDirection.Forward;

    // Both ends are checkpoints of the route (its stops), copied so the history keeps them if the route changes.
    [MaxLength(200)]
    public string PickupName { get; set; } = "";
    public double PickupLat { get; set; }
    public double PickupLng { get; set; }
    public int PickupOrder { get; set; }

    [MaxLength(200)]
    public string DestinationName { get; set; } = "";
    public double DestinationLat { get; set; }
    public double DestinationLng { get; set; }
    public int DestinationOrder { get; set; }

    // Along the route between the two checkpoints, and the fare worked out from it (route rates, never time).
    public double DistanceKm { get; set; }
    public decimal Fare { get; set; }

    [MaxLength(10)]
    public string PaymentMethod { get; set; } = BookingPaymentMethod.Cash;
    [MaxLength(10)]
    public string PaymentStatus { get; set; } = BookingPaymentStatus.Pending;
    public DateTime? PaymentConfirmedAt { get; set; }
    public Guid? PaymentConfirmedBy { get; set; }

    [MaxLength(12)]
    public string Status { get; set; } = BookingStatus.Pending;

    // A pending request with no answer by this time expires, and so does an accepted one never boarded by then.
    public DateTime ExpiresAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? AcceptedAt { get; set; }
    public DateTime? RejectedAt { get; set; }
    public DateTime? BoardedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime? CancelledAt { get; set; }
    public DateTime? ExpiredAt { get; set; }

    // Who acted (passenger or crew member) and why, for rejections and cancellations.
    public Guid? ActedBy { get; set; }
    [MaxLength(300)]
    public string? Reason { get; set; }

    // Set once the passenger has been told the bus is close, so they are told only once.
    public DateTime? ApproachNotifiedAt { get; set; }

    // Optimistic concurrency: two crew taps, or a cancel racing an accept, cannot both win.
    public uint Version { get; set; }
}
