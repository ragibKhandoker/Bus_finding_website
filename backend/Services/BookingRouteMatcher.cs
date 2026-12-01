using SmartCommute.Server.Models;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Services;

// A checkpoint the passenger chose: a stop name with its coordinates.
public record BookingCheckpoint(string Name, double Lat, double Lng);

// How a route serves a pickup: which of its stops (by index in stored order) are the pickup and the destination,
// the direction of travel and the distance ridden along the route.
public record BookingLeg(int PickupIndex, int DestinationIndex, string Direction, double DistanceKm,
    BusStopViewModel Pickup, BusStopViewModel Destination);

// Route matching for on-demand pickups. A bus is only offered when its own route already passes the pickup and then
// the destination, in its direction of travel, so a pickup never pulls a bus off its route:
//   * each end must be one of the route's stops, found by coordinates (within the tolerance), never by name alone;
//   * the pickup must come before the destination in the direction travelled (a one-way route only runs forward);
//   * a bus sharing its live position must be heading that way and must not have passed the pickup yet.
public static class BookingRouteMatcher
{
    // A live bus this far past the pickup (along the route) has passed it.
    public const double PassedKm = 0.15;

    // The route's stops in stored order (Order), skipping ones without usable coordinates.
    public static List<BusStopViewModel> Ordered(BusViewModel route) =>
        route.Stops.Where(Usable).OrderBy(s => s.Order).ToList();

    private static bool Usable(BusStopViewModel s) =>
        double.IsFinite(s.Lat) && double.IsFinite(s.Lng) && !(s.Lat == 0 && s.Lng == 0);

    // The index of the route stop that is this checkpoint: within the tolerance of its coordinates, preferring a stop
    // of the same name, otherwise the closest. -1 when no stop of the route is close enough. A stop with the same name
    // somewhere else (another "Bus Stand") is not a match.
    public static int FindStop(IReadOnlyList<BusStopViewModel> stops, BookingCheckpoint point, double toleranceMeters)
    {
        var key = BusRouteMatcher.Normalize(point.Name);
        var best = -1;
        var bestScore = double.MaxValue;
        for (var i = 0; i < stops.Count; i++)
        {
            var meters = GeoService.HaversineKm(point.Lat, point.Lng, stops[i].Lat, stops[i].Lng) * 1000;
            if (meters > toleranceMeters)
            {
                continue;
            }
            // Same-name stops win over closer stops with other names.
            var score = (BusRouteMatcher.Normalize(stops[i].Name) == key ? 0 : 1_000_000) + meters;
            if (score < bestScore)
            {
                bestScore = score;
                best = i;
            }
        }
        return best;
    }

    // Whether the route serves this pickup and destination, and how. Error explains why not.
    public static (BookingLeg? Leg, string? Error) Match(BusViewModel route, BookingCheckpoint pickup, BookingCheckpoint destination, double toleranceMeters)
    {
        var stops = Ordered(route);
        var from = FindStop(stops, pickup, toleranceMeters);
        if (from < 0)
        {
            return (null, $"{route.BusName} does not stop at {pickup.Name}.");
        }
        var to = FindStop(stops, destination, toleranceMeters);
        if (to < 0)
        {
            return (null, $"{route.BusName} does not go to {destination.Name}.");
        }
        if (from == to)
        {
            return (null, "Your pickup and destination are the same stop.");
        }
        var direction = from < to ? DriverTripDirection.Forward : DriverTripDirection.Return;
        if (direction == DriverTripDirection.Return && !route.RunsBothWays)
        {
            return (null, $"{route.BusName} only runs one way, so it does not go from {stops[from].Name} to {stops[to].Name}.");
        }
        return (new BookingLeg(from, to, direction, Math.Round(KmBetween(stops, from, to), 2), stops[from], stops[to]), null);
    }

    // Distance along the route between two stop indexes, either way.
    public static double KmBetween(IReadOnlyList<BusStopViewModel> stops, int a, int b)
    {
        var (start, end) = a < b ? (a, b) : (b, a);
        double km = 0;
        for (var i = start; i < end; i++)
        {
            km += GeoService.HaversineKm(stops[i].Lat, stops[i].Lng, stops[i + 1].Lat, stops[i + 1].Lng);
        }
        return km;
    }

    // How far a bus at (lat, lng) still has to go along the route to reach the pickup, travelling `direction`.
    // Negative once it has passed the pickup. Null when the position cannot be placed on the route.
    public static double? KmToPickup(IReadOnlyList<BusStopViewModel> stops, string direction, int pickupIndex, double lat, double lng)
    {
        if (!double.IsFinite(lat) || !double.IsFinite(lng) || stops.Count < 2)
        {
            return null;
        }
        var travel = stops.Select(s => new BusStop { Name = s.Name, Lat = s.Lat, Lng = s.Lng, Order = s.Order }).ToList();
        var pickupInTravel = pickupIndex;
        if (direction == DriverTripDirection.Return)
        {
            travel.Reverse();
            pickupInTravel = stops.Count - 1 - pickupIndex;
        }
        var progress = RouteProgress.Compute(travel, lat, lng);
        if (progress is null)
        {
            return null;
        }
        double pickupKm = 0;
        for (var i = 0; i < pickupInTravel; i++)
        {
            pickupKm += GeoService.HaversineKm(travel[i].Lat, travel[i].Lng, travel[i + 1].Lat, travel[i + 1].Lng);
        }
        return Math.Round(pickupKm - progress.TravelledKm, 2);
    }

    // Minutes to cover the distance at the bus's speed (its live speed when moving, else its usual average).
    public static int? EtaMinutes(double? km, double? liveSpeedKmh, double averageSpeedKmh)
    {
        if (km is not { } distance || distance < 0)
        {
            return null;
        }
        var speed = liveSpeedKmh is > 5 and < 90 ? liveSpeedKmh.Value : averageSpeedKmh is > 0 ? averageSpeedKmh : 20;
        return (int)Math.Ceiling(distance / speed * 60);
    }
}
