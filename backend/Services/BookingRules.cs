using System.Security.Cryptography;
using SmartCommute.Server.Models;

namespace SmartCommute.Server.Services;

// The booking lifecycle, checked on the server for every change (the app's buttons are only a convenience):
//   PENDING → ACCEPTED → BOARDED → COMPLETED, and PENDING → REJECTED, PENDING/ACCEPTED → CANCELLED or EXPIRED.
// Payment is separate: PENDING → PAID, only after boarding, only by the bus's crew. Each method returns why the
// change is not allowed, or null when it is.
public static class BookingRules
{
    public static bool IsActive(string status) => BookingStatus.Active.Contains(status);

    public static string? CanCancelByPassenger(BusBooking b) => b.Status switch
    {
        BookingStatus.Pending or BookingStatus.Accepted => null,
        BookingStatus.Boarded => "You are already on the bus, so this booking can no longer be cancelled.",
        _ => $"This booking is already {Word(b.Status)}.",
    };

    public static string? CanAnswer(BusBooking b) => b.Status == BookingStatus.Pending
        ? null
        : $"This request is already {Word(b.Status)}.";

    // The crew may call off a pickup they accepted (traffic, road closed…), with a reason, before boarding.
    public static string? CanCancelPickup(BusBooking b) => b.Status switch
    {
        BookingStatus.Accepted => null,
        BookingStatus.Pending => "Accept or reject this request instead.",
        _ => $"This booking is already {Word(b.Status)}.",
    };

    public static string? CanBoard(BusBooking b) => b.Status switch
    {
        BookingStatus.Accepted => null,
        BookingStatus.Pending => "Accept this request before confirming boarding.",
        BookingStatus.Boarded => "This passenger's boarding is already confirmed.",
        _ => $"This booking is {Word(b.Status)}, so the passenger cannot board with it.",
    };

    // Cash is taken after boarding, and never twice.
    public static string? CanConfirmPayment(BusBooking b)
    {
        if (b.PaymentStatus == BookingPaymentStatus.Paid)
        {
            return "This fare is already marked as paid.";
        }
        return b.Status is BookingStatus.Boarded or BookingStatus.Completed
            ? null
            : "Confirm boarding first; the fare is paid in cash on the bus.";
    }

    public static string? CanComplete(BusBooking b) => b.Status switch
    {
        BookingStatus.Boarded => null,
        BookingStatus.Pending or BookingStatus.Accepted => "The passenger has not boarded yet, so the journey cannot be completed.",
        BookingStatus.Completed => "This journey is already completed.",
        _ => $"This booking is {Word(b.Status)}.",
    };

    // Seats still free on a vehicle: neither taken by a passenger on board nor held for an accepted pickup.
    public static int FreeSeats(IndividualBus v) =>
        Math.Max(0, v.TotalPassengerCapacity - v.CurrentPassengerCount - v.ReservedSeats);

    public static string Word(string status) => status.ToLowerInvariant();

    // Booking IDs look like "SD-2026-4K7Q2M": short to read out and type, no 0/O or 1/I to mix up. Uniqueness is
    // guaranteed by a unique index; the caller retries in the rare case of a clash.
    private const string Alphabet = "23456789ABCDEFGHJKLMNPQRSTUVWXYZ";
    public static string NewCode(DateTime utcNow)
    {
        Span<char> part = stackalloc char[6];
        for (var i = 0; i < part.Length; i++)
        {
            part[i] = Alphabet[RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }
        return $"SD-{DhakaTime.FromUtc(utcNow).Year}-{new string(part)}";
    }

    // What a conductor types, made comparable: upper case, spaces removed, and "SD2026…" read as "SD-2026-…".
    public static string NormalizeCode(string? text)
    {
        var raw = new string((text ?? "").Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        return raw.Length == 12 && raw.StartsWith("SD", StringComparison.Ordinal)
            ? $"SD-{raw[2..6]}-{raw[6..]}"
            : (text ?? "").Trim().ToUpperInvariant();
    }
}
