using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Npgsql;
using SmartCommute.Server.Data;
using SmartCommute.Server.Models;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Services;

// On-demand bus pickup bookings (Pathao-style), end to end:
//   passenger: find buses whose route passes the pickup and then the destination → book one → see it accepted,
//              track the bus, board, pay cash → booking history;
//   crew (the driver account assigned to the vehicle, acting as driver/conductor): answer requests → stop at the
//              pickup checkpoint → verify the Booking ID → confirm boarding → confirm cash → confirm drop-off;
//   admin: every booking, payment records and the daily cash collected.
//
// Seats: a booking holds no seat while PENDING. Accepting reserves one (ReservedSeats + 1) only if a seat is free;
// boarding turns it into an occupied seat (ReservedSeats − 1, CurrentPassengerCount + 1); drop-off frees it
// (CurrentPassengerCount − 1); a cancel or expiry after accepting gives the reserved seat back. The vehicle row is
// updated with optimistic concurrency (its Version), so two accepts can never take the same last seat.
//
// Real time: the app refreshes the booking every few seconds (the project has no SignalR), and every step also
// sends an in-app notification. Live position comes from the crew's GPS sharing (LiveLocation); without it the bus
// is listed as not live and no arrival time is guessed.
public class BusBookingService(AppDbContext db, BusRouteCache routes, NotificationService notifications,
    IOptions<BookingOptions> bookingOptions, IOptions<LiveLocationOptions> liveOptions, ILogger<BusBookingService> logger)
{
    private BookingOptions Options => bookingOptions.Value;

    // ---------------------------------------------------------------- shared

    // Bookings past their time: an unanswered request, or an accepted pickup never boarded (its seat is given back).
    // Run before every read and change, so nobody ever sees or acts on a stale booking.
    public async Task<int> ExpireDueAsync(DateTime now)
    {
        var due = await db.BusBookings
            .Where(b => (b.Status == BookingStatus.Pending || b.Status == BookingStatus.Accepted) && b.ExpiresAt <= now)
            .OrderBy(b => b.ExpiresAt).Take(100).ToListAsync();
        var expired = 0;
        foreach (var booking in due)
        {
            try
            {
                if (booking.Status == BookingStatus.Accepted)
                {
                    await ReleaseReservedSeatAsync(booking.IndividualBusId);
                }
                var wasAccepted = booking.Status == BookingStatus.Accepted;
                booking.Status = BookingStatus.Expired;
                booking.ExpiredAt = now;
                booking.UpdatedAt = now;
                notifications.Notify(booking.PassengerId, "Booking expired",
                    wasAccepted
                        ? $"Booking {booking.Code} expired because boarding was not confirmed in time. Book again if you still need a bus."
                        : $"Booking {booking.Code} expired because the bus crew did not answer in time. Try another bus.",
                    NotificationTypes.Warning, "/book-bus", NotificationCategories.Booking, relatedId: booking.Id);
                await db.SaveChangesAsync();
                expired++;
            }
            catch (DbUpdateConcurrencyException)
            {
                // Someone acted on it at the same moment (accepted, boarded…): their change stands. The rest are
                // left for the next call, which reads them fresh.
                db.ChangeTracker.Clear();
                break;
            }
        }
        return expired;
    }

    // Takes one reserved seat back. Saved with the caller's change; a concurrent change to the vehicle makes that
    // save fail as a whole (its Version), so seats are never given back twice.
    private async Task ReleaseReservedSeatAsync(Guid vehicleId)
    {
        var vehicle = await db.IndividualBuses.FirstOrDefaultAsync(v => v.Id == vehicleId);
        if (vehicle is not null)
        {
            vehicle.ReservedSeats = Math.Max(0, vehicle.ReservedSeats - 1);
        }
    }

    private async Task<Dictionary<Guid, Guid>> ActiveDriversByVehicleAsync(IEnumerable<Guid> vehicleIds)
    {
        var ids = vehicleIds.Distinct().ToList();
        return (await db.DriverBusAssignments.AsNoTracking()
                .Where(a => a.IsActive && a.IndividualBusId != null && ids.Contains(a.IndividualBusId.Value))
                .OrderByDescending(a => a.AssignedAt)
                .Select(a => new { VehicleId = a.IndividualBusId!.Value, a.DriverId })
                .ToListAsync())
            .GroupBy(x => x.VehicleId)
            .ToDictionary(g => g.Key, g => g.First().DriverId);
    }

    // The vehicles this driver is assigned to (the buses whose bookings they may manage).
    private Task<List<Guid>> VehiclesOfDriverAsync(Guid driverId) => db.DriverBusAssignments.AsNoTracking()
        .Where(a => a.DriverId == driverId && a.IsActive && a.IndividualBusId != null)
        .Select(a => a.IndividualBusId!.Value)
        .Distinct()
        .ToListAsync();

    private record LiveFix(double Lat, double Lng, double? SpeedKmh, string Direction, DateTime UpdatedAt, string Freshness);

    // The live position of each vehicle whose crew is sharing it now (with the direction of their running trip).
    private async Task<Dictionary<Guid, LiveFix>> LiveFixesAsync(IEnumerable<Guid> vehicleIds, DateTime now)
    {
        var ids = vehicleIds.Distinct().ToList();
        var rows = await db.LiveLocations.AsNoTracking()
            .Where(l => l.IsSharing && l.IndividualBusId != null && ids.Contains(l.IndividualBusId.Value)
                        && l.Latitude != null && l.Longitude != null && l.LastUpdatedAt != null)
            .Select(l => new { VehicleId = l.IndividualBusId!.Value, l.Latitude, l.Longitude, l.Speed, l.LastUpdatedAt, Direction = l.Trip!.Direction })
            .ToListAsync();
        var result = new Dictionary<Guid, LiveFix>();
        foreach (var r in rows.OrderByDescending(r => r.LastUpdatedAt))
        {
            var freshness = RouteProgress.Freshness(r.LastUpdatedAt, now, liveOptions.Value);
            if (freshness != "unavailable" && !result.ContainsKey(r.VehicleId))
            {
                result[r.VehicleId] = new LiveFix(r.Latitude!.Value, r.Longitude!.Value, r.Speed, r.Direction, r.LastUpdatedAt!.Value, freshness);
            }
        }
        return result;
    }

    private static BookingCheckpoint? Checkpoint(BookingPointRequest? p) =>
        p is { Lat: { } lat, Lng: { } lng } && !string.IsNullOrWhiteSpace(p.Name) && double.IsFinite(lat) && double.IsFinite(lng)
        && Math.Abs(lat) <= 90 && Math.Abs(lng) <= 180
            ? new BookingCheckpoint(p.Name.Trim(), lat, lng)
            : null;

    private static BookingPointView Point(BusStopViewModel s) => new(s.Name, s.Lat, s.Lng, s.Order);

    // ---------------------------------------------------------------- passenger: finding a bus

    // Every bus that can pick the passenger up at the pickup checkpoint and take them to the destination: its route
    // passes both in that order, it has a free seat and a crew to answer, and (when live) it is heading that way and
    // has not passed the pickup. Live buses nearest first, then the others.
    public async Task<ServiceResult<List<AvailableBusView>>> AvailableAsync(BookingPointRequest? pickupRequest, BookingPointRequest? destinationRequest, CancellationToken ct)
    {
        var pickup = Checkpoint(pickupRequest);
        var destination = Checkpoint(destinationRequest);
        if (pickup is null || destination is null)
        {
            return ServiceResult<List<AvailableBusView>>.BadRequest("Choose a pickup checkpoint and a destination.");
        }
        var now = DateTime.UtcNow;
        await ExpireDueAsync(now);

        var legs = new Dictionary<Guid, (BusViewModel Route, BookingLeg Leg)>();
        foreach (var route in await routes.AllAsync(ct))
        {
            var (leg, _) = BookingRouteMatcher.Match(route, pickup, destination, Options.PickupToleranceMeters);
            if (leg is not null && Guid.TryParse(route.Id, out var routeId))
            {
                legs[routeId] = (route, leg);
            }
        }
        if (legs.Count == 0)
        {
            return ServiceResult<List<AvailableBusView>>.Ok([], "No bus route goes from your pickup to your destination.");
        }

        var routeIds = legs.Keys.ToList();
        var vehicles = await db.IndividualBuses.AsNoTracking().Where(v => routeIds.Contains(v.BusId) && v.Status == "active").ToListAsync(ct);
        var drivers = await ActiveDriversByVehicleAsync(vehicles.Select(v => v.Id));
        var live = await LiveFixesAsync(vehicles.Select(v => v.Id), now);

        var result = new List<AvailableBusView>();
        foreach (var v in vehicles)
        {
            var (route, leg) = legs[v.BusId];
            var free = BookingRules.FreeSeats(v);
            // Only buses that can actually take the passenger: a free seat and a crew member to answer.
            if (free <= 0 || !drivers.ContainsKey(v.Id))
            {
                continue;
            }
            var stops = BookingRouteMatcher.Ordered(route);
            double? km = null;
            int? eta = null;
            var isLive = live.TryGetValue(v.Id, out var fix);
            if (isLive)
            {
                // A live bus going the other way, or already past the pickup, cannot stop for this passenger.
                if (fix!.Direction != leg.Direction)
                {
                    continue;
                }
                km = BookingRouteMatcher.KmToPickup(stops, leg.Direction, leg.PickupIndex, fix.Lat, fix.Lng);
                if (km < -BookingRouteMatcher.PassedKm)
                {
                    continue;
                }
                km = km is { } k ? Math.Max(0, k) : null;
                eta = BookingRouteMatcher.EtaMinutes(km, fix.SpeedKmh, v.AverageSpeedKmh);
            }
            result.Add(new AvailableBusView(
                v.Id, v.BusId, route.BusName, route.RouteNumber, v.BusCode, v.BusType,
                $"{stops.First().Name} → {stops.Last().Name}", v.TotalPassengerCapacity, free,
                TripService.Fare(route, leg.DistanceKm), leg.DistanceKm, leg.Direction, Point(leg.Pickup), Point(leg.Destination),
                isLive, isLive ? fix!.Freshness : "not-live", fix?.Lat, fix?.Lng, km, eta, true,
                isLive ? null : "Live location is not shared right now, so the arrival time is not known."));
        }
        var ordered = result.OrderByDescending(b => b.Live).ThenBy(b => b.EtaMinutes ?? int.MaxValue).ThenByDescending(b => b.FreeSeats).ToList();
        return ServiceResult<List<AvailableBusView>>.Ok(ordered);
    }

    // ---------------------------------------------------------------- passenger: booking

    public async Task<ServiceResult<BookingView>> CreateAsync(Guid passengerId, CreateBookingRequest request)
    {
        var pickup = Checkpoint(request.Pickup);
        var destination = Checkpoint(request.Destination);
        if (request.VehicleId is not { } vehicleId || pickup is null || destination is null)
        {
            return ServiceResult<BookingView>.BadRequest("Choose a bus, a pickup checkpoint and a destination.");
        }
        var now = DateTime.UtcNow;
        await ExpireDueAsync(now);

        var existing = await db.BusBookings.AsNoTracking().FirstOrDefaultAsync(b => b.PassengerId == passengerId && BookingStatus.Active.Contains(b.Status));
        if (existing is not null)
        {
            return ServiceResult<BookingView>.Conflict($"You already have an active booking ({existing.Code}). Cancel it or finish that journey before booking another bus.");
        }
        var vehicle = await db.IndividualBuses.AsNoTracking().FirstOrDefaultAsync(v => v.Id == vehicleId);
        if (vehicle is null || vehicle.Status != "active")
        {
            return ServiceResult<BookingView>.NotFound("This bus is not available for booking.");
        }
        var route = await routes.ByIdAsync(vehicle.BusId);
        if (route is null)
        {
            return ServiceResult<BookingView>.NotFound("This bus has no route.");
        }
        var (leg, problem) = BookingRouteMatcher.Match(route, pickup, destination, Options.PickupToleranceMeters);
        if (leg is null)
        {
            return ServiceResult<BookingView>.Unprocessable(problem!);
        }
        if (BookingRules.FreeSeats(vehicle) <= 0)
        {
            return ServiceResult<BookingView>.Conflict("This bus is full. Choose another bus.");
        }
        var drivers = await ActiveDriversByVehicleAsync([vehicle.Id]);
        if (!drivers.TryGetValue(vehicle.Id, out var driverId))
        {
            return ServiceResult<BookingView>.Conflict("This bus has no crew on duty to accept bookings. Choose another bus.");
        }
        var live = await LiveFixesAsync([vehicle.Id], now);
        if (live.TryGetValue(vehicle.Id, out var fix))
        {
            if (fix.Direction != leg.Direction)
            {
                return ServiceResult<BookingView>.Conflict("This bus is going the other way right now. Choose another bus.");
            }
            if (BookingRouteMatcher.KmToPickup(BookingRouteMatcher.Ordered(route), leg.Direction, leg.PickupIndex, fix.Lat, fix.Lng) < -BookingRouteMatcher.PassedKm)
            {
                return ServiceResult<BookingView>.Conflict("This bus has already passed your pickup point. Choose another bus.");
            }
        }

        var booking = new BusBooking
        {
            PassengerId = passengerId, IndividualBusId = vehicle.Id, BusId = vehicle.BusId, DriverId = driverId, Direction = leg.Direction,
            PickupName = leg.Pickup.Name, PickupLat = leg.Pickup.Lat, PickupLng = leg.Pickup.Lng, PickupOrder = leg.Pickup.Order,
            DestinationName = leg.Destination.Name, DestinationLat = leg.Destination.Lat, DestinationLng = leg.Destination.Lng, DestinationOrder = leg.Destination.Order,
            DistanceKm = leg.DistanceKm, Fare = TripService.Fare(route, leg.DistanceKm),
            CreatedAt = now, UpdatedAt = now, ExpiresAt = now.AddMinutes(Options.PendingExpiryMinutes),
        };
        for (var attempt = 0; attempt < 4; attempt++)
        {
            booking.Code = BookingRules.NewCode(now);
            db.BusBookings.Add(booking);
            notifications.Notify(driverId, "New pickup request",
                $"Booking {booking.Code}: pick up a passenger at {booking.PickupName} going to {booking.DestinationName} (fare ৳{booking.Fare:0}, cash).",
                NotificationTypes.Info, "/driver/bookings", NotificationCategories.Booking, passengerId, booking.Id);
            try
            {
                await db.SaveChangesAsync();
                logger.LogInformation("Booking {Code} created by {Passenger} for vehicle {Vehicle}", booking.Code, passengerId, vehicle.Id);
                return ServiceResult<BookingView>.Created(await ViewAsync(booking.Id, forCrew: false), "Booking sent. Waiting for the bus crew to accept.");
            }
            catch (DbUpdateException e) when (IsUniqueViolation(e, "ix_bus_bookings_one_active_per_passenger"))
            {
                db.ChangeTracker.Clear();
                return ServiceResult<BookingView>.Conflict("You already have an active booking. Cancel it or finish that journey before booking another bus.");
            }
            catch (DbUpdateException e) when (IsUniqueViolation(e, null))
            {
                // A Booking ID clash (very rare): try again with a new ID.
                db.ChangeTracker.Clear();
                booking.Id = Guid.Empty;
            }
        }
        return ServiceResult<BookingView>.Conflict("Could not create the booking. Please try again.");
    }

    public async Task<ServiceResult<BookingView>> CancelByPassengerAsync(Guid passengerId, string code, string? reason)
    {
        var now = DateTime.UtcNow;
        await ExpireDueAsync(now);
        var booking = await db.BusBookings.FirstOrDefaultAsync(b => b.Code == BookingRules.NormalizeCode(code) && b.PassengerId == passengerId);
        if (booking is null)
        {
            return ServiceResult<BookingView>.NotFound("Booking not found.");
        }
        if (BookingRules.CanCancelByPassenger(booking) is { } problem)
        {
            return ServiceResult<BookingView>.Conflict(problem);
        }
        if (booking.Status == BookingStatus.Accepted)
        {
            await ReleaseReservedSeatAsync(booking.IndividualBusId);
        }
        var crew = booking.DriverId;
        booking.Status = BookingStatus.Cancelled;
        booking.CancelledAt = now;
        booking.UpdatedAt = now;
        booking.ActedBy = passengerId;
        booking.Reason = Clean(reason) ?? "Cancelled by the passenger.";
        if (crew is { } driverId)
        {
            notifications.Notify(driverId, "Pickup cancelled", $"The passenger cancelled booking {booking.Code} at {booking.PickupName}. You do not need to stop for them.",
                NotificationTypes.Warning, "/driver/bookings", NotificationCategories.Booking, passengerId, booking.Id);
        }
        return await SaveAsync(booking, "Booking cancelled.", forCrew: false);
    }

    public async Task<List<BookingView>> MineAsync(Guid passengerId, int limit = 50)
    {
        await ExpireDueAsync(DateTime.UtcNow);
        var ids = await db.BusBookings.AsNoTracking().Where(b => b.PassengerId == passengerId)
            .OrderByDescending(b => b.CreatedAt).Take(Math.Clamp(limit, 1, 100)).Select(b => b.Id).ToListAsync();
        var list = new List<BookingView>();
        foreach (var id in ids)
        {
            list.Add(await ViewAsync(id, forCrew: false, track: false));
        }
        return list;
    }

    // The passenger's booking, with where the bus is now. Also tells the passenger once when the bus is close.
    public async Task<ServiceResult<BookingView>> GetForPassengerAsync(Guid passengerId, string code)
    {
        await ExpireDueAsync(DateTime.UtcNow);
        var booking = await db.BusBookings.AsNoTracking().FirstOrDefaultAsync(b => b.Code == BookingRules.NormalizeCode(code) && b.PassengerId == passengerId);
        if (booking is null)
        {
            return ServiceResult<BookingView>.NotFound("Booking not found.");
        }
        var view = await ViewAsync(booking.Id, forCrew: false, track: true);
        await NotifyIfApproachingAsync(booking.Id, view.Tracking);
        return ServiceResult<BookingView>.Ok(view);
    }

    public async Task<BookingView?> ActiveForPassengerAsync(Guid passengerId)
    {
        await ExpireDueAsync(DateTime.UtcNow);
        var id = await db.BusBookings.AsNoTracking().Where(b => b.PassengerId == passengerId && BookingStatus.Active.Contains(b.Status))
            .Select(b => (Guid?)b.Id).FirstOrDefaultAsync();
        if (id is null)
        {
            return null;
        }
        var view = await ViewAsync(id.Value, forCrew: false, track: true);
        await NotifyIfApproachingAsync(id.Value, view.Tracking);
        return view;
    }

    // ---------------------------------------------------------------- crew (driver/conductor)

    // A booking of one of this crew member's buses, or null: another bus's booking is "not found", so a Booking ID
    // tells nothing about other buses' passengers.
    private async Task<BusBooking?> CrewBookingAsync(Guid driverId, string code)
    {
        var vehicles = await VehiclesOfDriverAsync(driverId);
        var normalized = BookingRules.NormalizeCode(code);
        return await db.BusBookings.FirstOrDefaultAsync(b => b.Code == normalized && vehicles.Contains(b.IndividualBusId));
    }

    public async Task<List<BookingView>> CrewQueueAsync(Guid driverId)
    {
        await ExpireDueAsync(DateTime.UtcNow);
        var vehicles = await VehiclesOfDriverAsync(driverId);
        var ids = await db.BusBookings.AsNoTracking()
            .Where(b => vehicles.Contains(b.IndividualBusId) && BookingStatus.Active.Contains(b.Status))
            .OrderBy(b => b.CreatedAt).Select(b => b.Id).ToListAsync();
        var list = new List<BookingView>();
        foreach (var id in ids)
        {
            list.Add(await ViewAsync(id, forCrew: true, track: true));
        }
        return list;
    }

    public async Task<ServiceResult<BookingView>> CrewSearchAsync(Guid driverId, string code)
    {
        await ExpireDueAsync(DateTime.UtcNow);
        var booking = await CrewBookingAsync(driverId, code);
        return booking is null
            ? ServiceResult<BookingView>.NotFound("No booking with this ID on your bus. Check the ID with the passenger.")
            : ServiceResult<BookingView>.Ok(await ViewAsync(booking.Id, forCrew: true, track: true));
    }

    public async Task<ServiceResult<BookingView>> AcceptAsync(Guid driverId, string code)
    {
        var now = DateTime.UtcNow;
        await ExpireDueAsync(now);
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var booking = await CrewBookingAsync(driverId, code);
            if (booking is null)
            {
                return ServiceResult<BookingView>.NotFound("No booking with this ID on your bus.");
            }
            if (BookingRules.CanAnswer(booking) is { } problem)
            {
                return ServiceResult<BookingView>.Conflict(problem);
            }
            var vehicle = await db.IndividualBuses.FirstAsync(v => v.Id == booking.IndividualBusId);
            if (BookingRules.FreeSeats(vehicle) <= 0)
            {
                return ServiceResult<BookingView>.Conflict("Your bus has no free seat for this passenger. Reject the request so they can find another bus.");
            }
            vehicle.ReservedSeats += 1;
            booking.Status = BookingStatus.Accepted;
            booking.AcceptedAt = now;
            booking.UpdatedAt = now;
            booking.DriverId = driverId;
            booking.ActedBy = driverId;
            booking.ExpiresAt = now.AddMinutes(Options.AcceptedExpiryMinutes);
            notifications.Notify(booking.PassengerId, "Your bus is coming",
                $"Booking {booking.Code} was accepted. Wait at {booking.PickupName}; the bus will stop for you. Show your Booking ID to the conductor and pay ৳{booking.Fare:0} in cash.",
                NotificationTypes.Success, "/book-bus", NotificationCategories.Booking, driverId, booking.Id);
            try
            {
                await db.SaveChangesAsync();
                return ServiceResult<BookingView>.Ok(await ViewAsync(booking.Id, forCrew: true, track: true), "Booking accepted. A seat is held for this passenger.");
            }
            catch (DbUpdateConcurrencyException)
            {
                // The seat count or the booking changed at the same moment: look again with fresh numbers.
                db.ChangeTracker.Clear();
            }
        }
        return ServiceResult<BookingView>.Conflict("The bus or this booking changed at the same moment. Please try again.");
    }

    public async Task<ServiceResult<BookingView>> RejectAsync(Guid driverId, string code, string? reason)
    {
        var now = DateTime.UtcNow;
        await ExpireDueAsync(now);
        var booking = await CrewBookingAsync(driverId, code);
        if (booking is null)
        {
            return ServiceResult<BookingView>.NotFound("No booking with this ID on your bus.");
        }
        if (BookingRules.CanAnswer(booking) is { } problem)
        {
            return ServiceResult<BookingView>.Conflict(problem);
        }
        booking.Status = BookingStatus.Rejected;
        booking.RejectedAt = now;
        booking.UpdatedAt = now;
        booking.ActedBy = driverId;
        booking.Reason = Clean(reason) ?? "The bus crew could not take this request.";
        notifications.Notify(booking.PassengerId, "Booking not accepted",
            $"Booking {booking.Code} was not accepted: {booking.Reason} Please choose another bus.",
            NotificationTypes.Warning, "/book-bus", NotificationCategories.Booking, driverId, booking.Id);
        return await SaveAsync(booking, "Booking rejected.", forCrew: true);
    }

    // The crew cannot reach the pickup after all (traffic, road closed…): a reason is required, the seat is freed
    // and the passenger is told to find another bus.
    public async Task<ServiceResult<BookingView>> CancelPickupAsync(Guid driverId, string code, string? reason)
    {
        var why = Clean(reason);
        if (why is null)
        {
            return ServiceResult<BookingView>.BadRequest("Tell the passenger why the bus cannot pick them up.");
        }
        var now = DateTime.UtcNow;
        await ExpireDueAsync(now);
        var booking = await CrewBookingAsync(driverId, code);
        if (booking is null)
        {
            return ServiceResult<BookingView>.NotFound("No booking with this ID on your bus.");
        }
        if (BookingRules.CanCancelPickup(booking) is { } problem)
        {
            return ServiceResult<BookingView>.Conflict(problem);
        }
        await ReleaseReservedSeatAsync(booking.IndividualBusId);
        booking.Status = BookingStatus.Cancelled;
        booking.CancelledAt = now;
        booking.UpdatedAt = now;
        booking.ActedBy = driverId;
        booking.Reason = why;
        notifications.Notify(booking.PassengerId, "Pickup cancelled by the bus",
            $"The bus cannot pick you up for booking {booking.Code}: {why} Please book another bus.",
            NotificationTypes.Warning, "/book-bus", NotificationCategories.Booking, driverId, booking.Id);
        return await SaveAsync(booking, "Pickup cancelled. The passenger has been told.", forCrew: true);
    }

    public async Task<ServiceResult<BookingView>> BoardAsync(Guid driverId, string code)
    {
        var now = DateTime.UtcNow;
        await ExpireDueAsync(now);
        var booking = await CrewBookingAsync(driverId, code);
        if (booking is null)
        {
            return ServiceResult<BookingView>.NotFound("No booking with this ID on your bus. Check the ID with the passenger.");
        }
        if (BookingRules.CanBoard(booking) is { } problem)
        {
            return ServiceResult<BookingView>.Conflict(problem);
        }
        var vehicle = await db.IndividualBuses.FirstAsync(v => v.Id == booking.IndividualBusId);
        // The reserved seat becomes an occupied one.
        vehicle.ReservedSeats = Math.Max(0, vehicle.ReservedSeats - 1);
        vehicle.CurrentPassengerCount = Math.Min(vehicle.TotalPassengerCapacity, vehicle.CurrentPassengerCount + 1);
        booking.Status = BookingStatus.Boarded;
        booking.BoardedAt = now;
        booking.UpdatedAt = now;
        booking.ActedBy = driverId;
        notifications.Notify(booking.PassengerId, "You are on board",
            $"Boarding confirmed for booking {booking.Code}. Please pay ৳{booking.Fare:0} to the conductor in cash.",
            NotificationTypes.Success, "/book-bus", NotificationCategories.Booking, driverId, booking.Id);
        return await SaveAsync(booking, "Boarding confirmed.", forCrew: true);
    }

    // Cash is handed over inside the bus; only the crew of this bus can mark it received. Boarding does not.
    public async Task<ServiceResult<BookingView>> ConfirmPaymentAsync(Guid driverId, string code)
    {
        var now = DateTime.UtcNow;
        await ExpireDueAsync(now);
        var booking = await CrewBookingAsync(driverId, code);
        if (booking is null)
        {
            return ServiceResult<BookingView>.NotFound("No booking with this ID on your bus.");
        }
        if (BookingRules.CanConfirmPayment(booking) is { } problem)
        {
            return ServiceResult<BookingView>.Conflict(problem);
        }
        booking.PaymentStatus = BookingPaymentStatus.Paid;
        booking.PaymentConfirmedAt = now;
        booking.PaymentConfirmedBy = driverId;
        booking.UpdatedAt = now;
        notifications.Notify(booking.PassengerId, "Fare paid",
            $"The conductor confirmed your cash payment of ৳{booking.Fare:0} for booking {booking.Code}.",
            NotificationTypes.Success, "/book-bus", NotificationCategories.Booking, driverId, booking.Id);
        return await SaveAsync(booking, "Cash payment confirmed.", forCrew: true);
    }

    public async Task<ServiceResult<BookingView>> CompleteAsync(Guid driverId, string code)
    {
        var now = DateTime.UtcNow;
        await ExpireDueAsync(now);
        var booking = await CrewBookingAsync(driverId, code);
        if (booking is null)
        {
            return ServiceResult<BookingView>.NotFound("No booking with this ID on your bus.");
        }
        if (BookingRules.CanComplete(booking) is { } problem)
        {
            return ServiceResult<BookingView>.Conflict(problem);
        }
        var vehicle = await db.IndividualBuses.FirstAsync(v => v.Id == booking.IndividualBusId);
        vehicle.CurrentPassengerCount = Math.Max(0, vehicle.CurrentPassengerCount - 1);
        booking.Status = BookingStatus.Completed;
        booking.CompletedAt = now;
        booking.UpdatedAt = now;
        booking.ActedBy = driverId;
        notifications.Notify(booking.PassengerId, "Journey completed",
            booking.PaymentStatus == BookingPaymentStatus.Paid
                ? $"You reached {booking.DestinationName}. Thanks for riding with SmartCommute!"
                : $"You reached {booking.DestinationName}. The fare of ৳{booking.Fare:0} is still marked unpaid; please pay the conductor in cash.",
            NotificationTypes.Success, "/book-bus", NotificationCategories.Booking, driverId, booking.Id);
        var message = booking.PaymentStatus == BookingPaymentStatus.Paid ? "Drop-off confirmed. Journey completed." : "Drop-off confirmed. The fare is still unpaid.";
        return await SaveAsync(booking, message, forCrew: true);
    }

    public async Task<DriverBookingSummaryView> CrewSummaryAsync(Guid driverId, DateTime now)
    {
        await ExpireDueAsync(now);
        var (start, end) = DhakaDay(DateOnly.FromDateTime(DhakaTime.FromUtc(now)));
        var vehicles = await VehiclesOfDriverAsync(driverId);
        var today = await db.BusBookings.AsNoTracking()
            .Where(b => vehicles.Contains(b.IndividualBusId) && b.CreatedAt >= start && b.CreatedAt < end)
            .Select(b => new { b.Status, b.PaymentStatus, b.Fare, b.PaymentConfirmedBy, b.PaymentConfirmedAt })
            .ToListAsync();
        var collected = await db.BusBookings.AsNoTracking()
            .Where(b => b.PaymentConfirmedBy == driverId && b.PaymentConfirmedAt >= start && b.PaymentConfirmedAt < end)
            .Select(b => b.Fare).ToListAsync();
        var unpaid = await db.BusBookings.AsNoTracking()
            .Where(b => vehicles.Contains(b.IndividualBusId) && b.PaymentStatus == BookingPaymentStatus.Pending
                        && (b.Status == BookingStatus.Boarded || b.Status == BookingStatus.Completed) && b.BoardedAt >= start && b.BoardedAt < end)
            .Select(b => b.Fare).ToListAsync();
        int Count(string s) => today.Count(b => b.Status == s);
        return new DriverBookingSummaryView(DateOnly.FromDateTime(DhakaTime.FromUtc(now)).ToString("yyyy-MM-dd"), today.Count,
            Count(BookingStatus.Accepted), Count(BookingStatus.Boarded), Count(BookingStatus.Completed), Count(BookingStatus.Rejected),
            Count(BookingStatus.Cancelled), Count(BookingStatus.Expired), collected.Count, collected.Sum(), unpaid.Sum());
    }

    // Tells the passengers waiting for this crew's bus, once, when it comes within ApproachMeters of their pickup.
    // Called when the crew's phone sends a new location.
    public async Task NotifyApproachingForDriverAsync(Guid driverId)
    {
        var vehicles = await VehiclesOfDriverAsync(driverId);
        var waiting = await db.BusBookings.AsNoTracking()
            .Where(b => vehicles.Contains(b.IndividualBusId) && b.Status == BookingStatus.Accepted && b.ApproachNotifiedAt == null)
            .Select(b => b.Id).ToListAsync();
        foreach (var id in waiting)
        {
            var view = await ViewAsync(id, forCrew: false, track: true);
            await NotifyIfApproachingAsync(id, view.Tracking);
        }
    }

    private async Task NotifyIfApproachingAsync(Guid bookingId, BookingTrackingView? tracking)
    {
        if (tracking?.KmToPickup is not { } km || km * 1000 > Options.ApproachMeters || tracking.Passed)
        {
            return;
        }
        var booking = await db.BusBookings.FirstOrDefaultAsync(b => b.Id == bookingId);
        if (booking is null || booking.Status != BookingStatus.Accepted || booking.ApproachNotifiedAt is not null)
        {
            return;
        }
        booking.ApproachNotifiedAt = DateTime.UtcNow;
        notifications.Notify(booking.PassengerId, "Your bus is almost here",
            $"The bus for booking {booking.Code} is about {Math.Max(1, (int)Math.Round(km * 1000 / 50) * 50)} m from {booking.PickupName}"
            + (tracking.EtaMinutes is { } eta ? $" (about {Math.Max(1, eta)} min)." : "."),
            NotificationTypes.Info, "/book-bus", NotificationCategories.Booking, booking.DriverId, booking.Id);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
        }
    }

    // ---------------------------------------------------------------- admin

    public async Task<(List<BookingView> Items, int Total)> AdminListAsync(string? status, bool activeOnly, string? search, int page, int pageSize)
    {
        await ExpireDueAsync(DateTime.UtcNow);
        var query = db.BusBookings.AsNoTracking().AsQueryable();
        if (activeOnly)
        {
            query = query.Where(b => BookingStatus.Active.Contains(b.Status));
        }
        else if (!string.IsNullOrWhiteSpace(status) && BookingStatus.All.Contains(status.Trim().ToUpperInvariant()))
        {
            var s = status.Trim().ToUpperInvariant();
            query = query.Where(b => b.Status == s);
        }
        if (!string.IsNullOrWhiteSpace(search))
        {
            var code = BookingRules.NormalizeCode(search);
            query = query.Where(b => b.Code == code);
        }
        var total = await query.CountAsync();
        var size = Math.Clamp(pageSize, 1, 100);
        var ids = await query.OrderByDescending(b => b.CreatedAt).Skip((Math.Max(1, page) - 1) * size).Take(size).Select(b => b.Id).ToListAsync();
        var items = new List<BookingView>();
        foreach (var id in ids)
        {
            items.Add(await ViewAsync(id, forCrew: true, track: false));
        }
        return (items, total);
    }

    // Fares marked paid in cash, newest first.
    public async Task<(List<BookingView> Items, int Total)> AdminPaymentsAsync(int page, int pageSize)
    {
        var query = db.BusBookings.AsNoTracking().Where(b => b.PaymentStatus == BookingPaymentStatus.Paid);
        var total = await query.CountAsync();
        var size = Math.Clamp(pageSize, 1, 100);
        var ids = await query.OrderByDescending(b => b.PaymentConfirmedAt).Skip((Math.Max(1, page) - 1) * size).Take(size).Select(b => b.Id).ToListAsync();
        var items = new List<BookingView>();
        foreach (var id in ids)
        {
            items.Add(await ViewAsync(id, forCrew: true, track: false));
        }
        return (items, total);
    }

    // Cash collected on one Dhaka day, in total and per bus with its crew, and what boarded passengers still owe.
    public async Task<DailyCollectionView> DailyCollectionsAsync(DateOnly day)
    {
        var (start, end) = DhakaDay(day);
        var paid = await db.BusBookings.AsNoTracking()
            .Where(b => b.PaymentStatus == BookingPaymentStatus.Paid && b.PaymentConfirmedAt >= start && b.PaymentConfirmedAt < end)
            .Select(b => new { b.IndividualBusId, b.Fare, b.PaymentConfirmedBy, BusCode = b.IndividualBus!.BusCode, b.Bus!.BusName, b.Bus.RouteNumber })
            .ToListAsync();
        var owed = await db.BusBookings.AsNoTracking()
            .Where(b => b.PaymentStatus == BookingPaymentStatus.Pending && (b.Status == BookingStatus.Boarded || b.Status == BookingStatus.Completed)
                        && b.BoardedAt >= start && b.BoardedAt < end)
            .Select(b => b.Fare).ToListAsync();
        var crewIds = paid.Where(p => p.PaymentConfirmedBy != null).Select(p => p.PaymentConfirmedBy!.Value).Distinct().ToList();
        var names = await db.Users.AsNoTracking().Where(u => crewIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, u => u.Name);
        var rows = paid.GroupBy(p => new { p.IndividualBusId, p.PaymentConfirmedBy })
            .Select(g => new DailyCollectionRowView(g.Key.IndividualBusId, g.First().BusCode, g.First().BusName, g.First().RouteNumber,
                g.Key.PaymentConfirmedBy, g.Key.PaymentConfirmedBy is { } c && names.TryGetValue(c, out var n) ? n : null, g.Count(), g.Sum(x => x.Fare)))
            .OrderByDescending(r => r.CashCollected).ToList();
        return new DailyCollectionView(day.ToString("yyyy-MM-dd"), paid.Count, paid.Sum(p => p.Fare), owed.Count, owed.Sum(), rows);
    }

    // ---------------------------------------------------------------- helpers

    private static (DateTime Start, DateTime End) DhakaDay(DateOnly day)
    {
        var start = DhakaTime.ToUtc(day.ToDateTime(TimeOnly.MinValue));
        return (start, start.AddDays(1));
    }

    private async Task<ServiceResult<BookingView>> SaveAsync(BusBooking booking, string message, bool forCrew)
    {
        try
        {
            await db.SaveChangesAsync();
            logger.LogInformation("Booking {Code} is now {Status} / payment {Payment}", booking.Code, booking.Status, booking.PaymentStatus);
            return ServiceResult<BookingView>.Ok(await ViewAsync(booking.Id, forCrew, track: true), message);
        }
        catch (DbUpdateConcurrencyException)
        {
            db.ChangeTracker.Clear();
            return ServiceResult<BookingView>.Conflict("This booking changed at the same moment. Refresh and try again.");
        }
    }

    // The booking as the passenger or the crew sees it, optionally with where the bus is now.
    private async Task<BookingView> ViewAsync(Guid id, bool forCrew, bool track = true)
    {
        var b = await db.BusBookings.AsNoTracking().Include(x => x.Bus).Include(x => x.IndividualBus).Include(x => x.Passenger).FirstAsync(x => x.Id == id);
        BookingPassengerView? passenger = null;
        if (forCrew && b.Passenger is { } p)
        {
            var showPhone = b.Status is BookingStatus.Accepted or BookingStatus.Boarded;
            passenger = new BookingPassengerView(p.Name, p.IdentityVerified, showPhone ? p.Phone : null);
        }
        BookingTrackingView? tracking = null;
        if (track && b.Status is BookingStatus.Pending or BookingStatus.Accepted)
        {
            tracking = await TrackAsync(b);
        }
        return BookingView.From(b, b.Bus, b.IndividualBus, passenger, tracking);
    }

    private async Task<BookingTrackingView> TrackAsync(BusBooking b)
    {
        var now = DateTime.UtcNow;
        var live = await LiveFixesAsync([b.IndividualBusId], now);
        if (!live.TryGetValue(b.IndividualBusId, out var fix))
        {
            return new BookingTrackingView("not-live", null, null, null, null, null, false);
        }
        var route = await routes.ByIdAsync(b.BusId);
        double? km = null;
        if (route is not null && fix.Direction == b.Direction)
        {
            var stops = BookingRouteMatcher.Ordered(route);
            var index = stops.FindIndex(s => s.Order == b.PickupOrder);
            km = index < 0 ? null : BookingRouteMatcher.KmToPickup(stops, b.Direction, index, fix.Lat, fix.Lng);
        }
        var passed = km < -BookingRouteMatcher.PassedKm;
        var ahead = km is { } k ? Math.Max(0, k) : (double?)null;
        var speed = b.IndividualBus?.AverageSpeedKmh ?? 20;
        return new BookingTrackingView(fix.Freshness, fix.Lat, fix.Lng, fix.UpdatedAt, ahead,
            passed ? null : BookingRouteMatcher.EtaMinutes(ahead, fix.SpeedKmh, speed), passed);
    }

    private static string? Clean(string? text)
    {
        var t = string.Join(' ', (text ?? "").Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        return t.Length == 0 ? null : t.Length > 300 ? t[..300] : t;
    }

    private static bool IsUniqueViolation(DbUpdateException e, string? index) =>
        e.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg
        && (index is null || pg.ConstraintName == index);
}
