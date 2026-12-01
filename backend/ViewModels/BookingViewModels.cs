using SmartCommute.Server.Models;

namespace SmartCommute.Server.ViewModels;

public record BookingPointRequest(string? Name, double? Lat, double? Lng);

public record CreateBookingRequest(Guid? VehicleId, BookingPointRequest? Pickup, BookingPointRequest? Destination);

public record BookingReasonRequest(string? Reason);

public record BookingPointView(string Name, double Lat, double Lng, int Order);

// Where the bus is now relative to the pickup, when the crew is sharing its live location.
public record BookingTrackingView(string Freshness, double? BusLat, double? BusLng, DateTime? UpdatedAt, double? KmToPickup, int? EtaMinutes,
    bool Passed);

// What the crew sees about a passenger: enough to recognise them. The phone number only once the pickup is agreed.
public record BookingPassengerView(string Name, bool Verified, string? Phone);

public record BookingView(
    string BookingId, string Status, string PaymentStatus, string PaymentMethod, decimal Fare, double DistanceKm, string Direction,
    string BusName, string? RouteNumber, string? BusCode, string? BusType, Guid VehicleId, Guid RouteId,
    BookingPointView Pickup, BookingPointView Destination,
    DateTime CreatedAt, DateTime UpdatedAt, DateTime ExpiresAt, DateTime? AcceptedAt, DateTime? BoardedAt, DateTime? CompletedAt,
    DateTime? CancelledAt, DateTime? RejectedAt, DateTime? ExpiredAt, DateTime? PaymentConfirmedAt, string? Reason,
    bool CanCancel, BookingPassengerView? Passenger, BookingTrackingView? Tracking)
{
    public static BookingView From(BusBooking b, Bus? route, IndividualBus? vehicle, BookingPassengerView? passenger = null, BookingTrackingView? tracking = null) => new(
        b.Code, b.Status, b.PaymentStatus, b.PaymentMethod, b.Fare, b.DistanceKm, b.Direction,
        route?.BusName ?? "Bus", route?.RouteNumber, vehicle?.BusCode, vehicle?.BusType ?? route?.BusType, b.IndividualBusId, b.BusId,
        new BookingPointView(b.PickupName, b.PickupLat, b.PickupLng, b.PickupOrder),
        new BookingPointView(b.DestinationName, b.DestinationLat, b.DestinationLng, b.DestinationOrder),
        b.CreatedAt, b.UpdatedAt, b.ExpiresAt, b.AcceptedAt, b.BoardedAt, b.CompletedAt, b.CancelledAt, b.RejectedAt, b.ExpiredAt,
        b.PaymentConfirmedAt, b.Reason, b.Status is BookingStatus.Pending or BookingStatus.Accepted, passenger, tracking);
}

// One bus offered for a pickup.
public record AvailableBusView(
    Guid VehicleId, Guid RouteId, string BusName, string? RouteNumber, string BusCode, string BusType, string Route,
    int Capacity, int FreeSeats, decimal Fare, double DistanceKm, string Direction,
    BookingPointView Pickup, BookingPointView Destination,
    bool Live, string Freshness, double? BusLat, double? BusLng, double? KmToPickup, int? EtaMinutes, bool Bookable, string? Note);

// The nearest checkpoint to a GPS position, and whether it is close enough to count as "here".
public record NearestCheckpointView(string Name, double Lat, double Lng, double DistanceMeters, bool WithinTolerance, int ToleranceMeters);

public record DriverBookingSummaryView(string Date, int Requests, int Accepted, int Boarded, int Completed, int Rejected, int Cancelled,
    int Expired, int PaidCount, decimal CashCollected, decimal CashPending);

public record DailyCollectionRowView(Guid VehicleId, string BusCode, string BusName, string? RouteNumber, Guid? DriverId, string? DriverName,
    int PaidBookings, decimal CashCollected);

public record DailyCollectionView(string Date, int PaidBookings, decimal CashCollected, int UnpaidBoardedOrCompleted, decimal CashOutstanding,
    List<DailyCollectionRowView> ByBus);
