namespace SmartCommute.Server.Services;

// F20: Missed Boarding Assistant. Every number that shapes a prediction or a rule lives here, so it can be tuned in
// appsettings.json (section "Boarding") without a code change.
public class BoardingOptions
{
    // ---- Prediction (Bayesian smoothing with time decay) ----

    // Beta prior: (weighted successes + PriorSuccesses) / (weighted total + PriorSuccesses + PriorFailures).
    public double PriorSuccesses { get; set; } = 1;
    public double PriorFailures { get; set; } = 1;

    // A report loses half its weight every this many days, so recent reports count more than old ones.
    public double HalfLifeDays { get; set; } = 14;

    // Reports older than this are left out entirely.
    public int MaxAgeDays { get; set; } = 120;

    // Weighted (effective) sample size needed before a probability is shown, and for each confidence level.
    public double MinEffectiveSample { get; set; } = 10;
    public double MediumConfidenceSample { get; set; } = 20;
    public double HighConfidenceSample { get; set; } = 50;

    // Demo rows from the development seeder are only counted when this is on (never in production). With it on,
    // statistics are kept in this server's memory and never written to the shared stop_boarding_stats table, so a
    // local demo can never leak demo figures into another server reading the same database.
    public bool IncludeDemoData { get; set; }

    // In Development only: (re)create the reproducible Dhaka demo reports at startup (BoardingDemoSeeder).
    public bool SeedDemoData { get; set; }

    // How a Dhaka weekday is bucketed. Bangladesh works Sunday-Thursday; Friday is the weekly holiday and Saturday a
    // half-holiday for many offices. Days not listed are WORKDAY.
    public Dictionary<string, string> DayTypes { get; set; } = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Friday"] = "FRIDAY",
        ["Saturday"] = "SATURDAY",
    };

    // Public holidays ("2026-12-16"), counted as HOLIDAY.
    public List<string> Holidays { get; set; } = [];

    // ---- Sessions and reports ----

    // A wait with no report after this long expires.
    public int SessionMinutes { get; set; } = 90;

    // A report is still accepted this long after the session expired (the commuter may answer late).
    public int ReportGraceMinutes { get; set; } = 30;

    // New sessions per user per hour, on top of the request rate limit.
    public int MaxSessionsPerHour { get; set; } = 8;

    // A report sent sooner than this after starting the wait is kept but not counted (nobody waits 20 seconds).
    public int MinSecondsBeforeReport { get; set; } = 30;

    // More reports than this from one user in a day are kept but not counted.
    public int MaxCountedReportsPerDay { get; set; } = 12;

    // A second report by the same user for the same bus and stop within this many minutes is not counted.
    public int RepeatReportMinutes { get; set; } = 30;

    // ---- "Your bus is almost here" ----

    // A waiting commuter is told once when a bus of their route, heading their way and sharing live GPS, comes within
    // this distance of their stop along the route, or is expected there within this many minutes.
    public int ApproachMeters { get; set; } = 800;
    public int ApproachMinutes { get; set; } = 4;

    // ---- Suggestions ----

    // Another route's stop within this distance of the waiting stop counts as the same place.
    public int SameStopMeters { get; set; } = 250;

    // Alternative stops further than this (straight line) are not suggested.
    public double MaxWalkKm { get; set; } = 1.2;

    // Streets are not straight lines: walking distance = straight line x this factor.
    public double WalkDetourFactor { get; set; } = 1.3;
    public double WalkSpeedKmh { get; set; } = 4.5;

    // ---- Background job and caching ----

    public bool StatsJobEnabled { get; set; } = true;
    public int StatsIntervalMinutes { get; set; } = 10;
    public int CacheSeconds { get; set; } = 120;
}

public class JwtOptions
{
    public string Secret { get; set; } = "";
    public string Issuer { get; set; } = "SmartCommute";
    public string Audience { get; set; } = "SmartCommuteClients";
    public int ExpiryDays { get; set; } = 7;
}

public class RewardOptions
{
    // Used for distance-based fare estimates.
    public decimal FarePerKm { get; set; } = 30;
    public int GemsPerTrip { get; set; } = 10;
    public int GemsPerTaka { get; set; } = 50;
    public decimal WelcomeCashback { get; set; }
    public decimal WelcomeCoupon { get; set; }
    public decimal WelcomeDiscount { get; set; }
    public decimal GpayStartingBalance { get; set; } = 5000;
}

public class RideShareOptions
{
    // Most people one ride post can be for, counting the host: 6 is the host plus up to 5 riders. The database
    // refuses anything above 20.
    public int MaxParticipants { get; set; } = 6;
}

public class VerificationOptions
{
    // Largest verification image accepted, in bytes.
    public int MaxImageBytes { get; set; } = 5 * 1024 * 1024;

    // Where uploaded documents are kept, relative to the app folder. It must not be inside wwwroot.
    public string StoragePath { get; set; } = "App_Data/verification-images";
}

public class BusPhotoOptions
{
    // Largest bus photo accepted, in bytes.
    public int MaxImageBytes { get; set; } = 5 * 1024 * 1024;

    // Where bus photos are kept, relative to the app folder. They are public, but served through BusController so
    // only checked files with random names can ever be fetched.
    public string StoragePath { get; set; } = "App_Data/bus-photos";
}

public class GeoOptions
{
    public string NominatimBaseUrl { get; set; } = "https://nominatim.openstreetmap.org";
    public string OsrmBaseUrl { get; set; } = "https://router.project-osrm.org";
    public string UserAgent { get; set; } = "SmartCommuteDhaka/1.0";
}

// Outgoing email (password reset codes), sent from a Gmail account through the Gmail API over HTTPS: Render's free
// plan blocks SMTP. The client ID and secret are an OAuth client of the Google Cloud project; the refresh token comes
// from the OAuth Playground with the gmail.send scope, signed in as the sender. Secrets: put them in
// appsettings.Local.json or Render environment variables (Email__GmailClientSecret ...), never in appsettings.json.
// Any of them empty turns email codes off.
public class EmailOptions
{
    // The sender's Gmail address, the same account the refresh token was made with.
    public string From { get; set; } = "";
    public string FromName { get; set; } = "SmartCommute";
    public string GmailClientId { get; set; } = "";
    public string GmailClientSecret { get; set; } = "";
    public string GmailRefreshToken { get; set; } = "";
}

// "Continue with Google": the OAuth client ID from Google Cloud (Google Auth Platform → Clients). Not a secret; the
// frontend uses the same one (VITE_GOOGLE_CLIENT_ID). Empty turns Google sign-in off.
public class GoogleSignInOptions
{
    public string ClientId { get; set; } = "";
}

// Google Maps settings for the server. ServerApiKey is secret: set it in appsettings.Local.json or the
// GoogleMaps__ServerApiKey environment variable, never in the frontend.
public class GoogleMapsOptions
{
    public string ServerApiKey { get; set; } = "";
    public string RoutesBaseUrl { get; set; } = "https://routes.googleapis.com";
}

// F15 defaults. They seed the reward_settings row and the membership tiers the first time the server starts; after
// that the admin changes them on the Admin page and these values are not read again.
public class PromotionOptions
{
    public bool CashbackEnabled { get; set; } = true;
    public decimal CashbackPercent { get; set; } = 5;
    public decimal CashbackFixed { get; set; }
    public decimal CashbackMinFare { get; set; } = 20;
    public decimal CashbackMaxPerTrip { get; set; } = 10;
    public decimal CashbackMaxPerUserMonthly { get; set; } = 300;
    public int CashbackExpiryDays { get; set; } = 90;
    public bool AllowCouponStacking { get; set; }
    public bool AllowCouponWithCashback { get; set; } = true;
    public int NewUserDays { get; set; } = 30;
    public decimal FirstTripCashback { get; set; } = 10;
    public bool ReferralEnabled { get; set; } = true;
    public decimal ReferrerReward { get; set; } = 25;
    public decimal ReferredReward { get; set; } = 15;
    public int ReferralApplyDays { get; set; } = 7;
    public int MaxReferralRewardsPerMonth { get; set; } = 20;

    public List<TierOption> Tiers { get; set; } = [];

    // Adds example coupons and a campaign when the server runs in Development (never in production). Safe to run
    // on every start: nothing that already exists is changed.
    public bool SeedDemoOffers { get; set; } = true;

    // The background job that expires campaigns and cashback, reminds users of expiring coupons, announces new
    // campaigns and processes any completed trip whose rewards were missed.
    public bool LifecycleEnabled { get; set; } = true;
    public int LifecycleIntervalSeconds { get; set; } = 60;
}

public class TierOption
{
    public string Code { get; set; } = "";
    public string Name { get; set; } = "";
    public int MinTrips { get; set; }
    public decimal MinSpend { get; set; }
    public decimal ExtraCashbackPercent { get; set; }
    public decimal ExtraCapPerTrip { get; set; }
    public decimal ExtraMonthlyCap { get; set; }
    public string Benefits { get; set; } = "";
}

// F17: pictures of lost and found items.
public class LostFoundOptions
{
    public int MaxImageBytes { get; set; } = 5 * 1024 * 1024;

    // Relative to the app folder, outside wwwroot; files are served only through LostFoundController.
    public string StoragePath { get; set; } = "App_Data/lost-found-images";
}

// F18: evidence pictures for complaints. Private: only the person who complained and admins can see them.
public class ComplaintOptions
{
    public int MaxImageBytes { get; set; } = 5 * 1024 * 1024;
    public int MaxImages { get; set; } = 3;
    public string StoragePath { get; set; } = "App_Data/complaint-evidence";
}

// F20: the optional photo on a route or stop suggestion.
public class RouteSuggestionOptions
{
    public int MaxImageBytes { get; set; } = 5 * 1024 * 1024;

    // Private folder for the photos, relative to the app folder. It must not be inside wwwroot.
    public string StoragePath { get; set; } = "App_Data/route-suggestions";
}

// F21: driver registration documents and the encryption of licence and NID numbers.
public class DriverVerificationOptions
{
    // Largest document image accepted, in bytes.
    public int MaxImageBytes { get; set; } = 5 * 1024 * 1024;

    // Private folder for document images, relative to the app folder. It must not be inside wwwroot.
    public string StoragePath { get; set; } = "App_Data/driver-documents";

    // Base64 of 32 random bytes used to encrypt licence and NID numbers (and, derived from it, to hash them for the
    // duplicate check). Set it in appsettings.Local.json or DriverVerification__EncryptionKey. When it is empty a key
    // is derived from Jwt:Secret, so keep that secret stable, or set this key, before drivers register: changing
    // the key later makes the stored numbers unreadable.
    public string EncryptionKey { get; set; } = "";

    // Bangladesh NIDs are 10 or 17 digits (older cards 13).
    public string NidPattern { get; set; } = @"^(\d{10}|\d{13}|\d{17})$";

    // Bangladesh licence numbers, e.g. "DK0123456L00001": letters, digits, '-' and '/', 6 to 25 characters.
    public string LicensePattern { get; set; } = @"^[A-Z0-9][A-Z0-9/-]{4,23}[A-Z0-9]$";

    public int MinimumAge { get; set; } = 18;

    // Applications per client address per 10 minutes.
    public int RegistrationsPerWindow { get; set; } = 5;
}

// F22: when a scheduled trip may be started and when it counts as missed.
public class DriverTripOptions
{
    // A trip can be started from this many minutes before its scheduled departure...
    public int StartWindowMinutesBefore { get; set; } = 30;

    // ...until this many minutes after it. A trip still not started by then is marked MISSED.
    public int MissedAfterMinutes { get; set; } = 60;

    // The "your duty starts soon" notification is sent this many minutes before departure.
    public int ReminderMinutesBefore { get; set; } = 30;

    // The background job that marks missed trips and sends reminders.
    public bool LifecycleEnabled { get; set; } = true;
    public int LifecycleIntervalSeconds { get; set; } = 60;
}

// F23: live bus locations.
// On-demand bus pickup bookings (BusBookingService).
public class BookingOptions
{
    // A GPS position counts as "at" a checkpoint within this distance; further away the nearest checkpoint is
    // suggested instead. Also the tolerance when matching a chosen checkpoint to a route's stop by coordinates.
    public int PickupToleranceMeters { get; set; } = 400;

    // A request the crew has not answered in this time expires.
    public int PendingExpiryMinutes { get; set; } = 10;

    // An accepted booking whose passenger has not boarded in this time expires and frees its seat.
    public int AcceptedExpiryMinutes { get; set; } = 60;

    // The passenger is told "your bus is almost here" once the bus is this close to the pickup checkpoint.
    public int ApproachMeters { get; set; } = 600;
}

public class LiveLocationOptions
{
    // A fix this recent is "live"; up to DelayedSeconds old it is "delayed"; older it is "unavailable" (last known).
    public int LiveSeconds { get; set; } = 15;
    public int DelayedSeconds { get; set; } = 60;

    // Buses with no update for this long drop off the active map (they are still shown, as unavailable, when
    // opened directly while sharing).
    public int ActiveListMinutes { get; set; } = 10;

    // Updates closer together than this are accepted but not written again.
    public int MinUpdateIntervalSeconds { get; set; } = 2;

    // Coordinates must fall in this box around Dhaka (the routes are Dhaka-only).
    public double MinLatitude { get; set; } = 23.55;
    public double MaxLatitude { get; set; } = 24.10;
    public double MinLongitude { get; set; } = 90.15;
    public double MaxLongitude { get; set; } = 90.70;

    // Fixes less precise than this (metres) are refused, so a wildly wrong position is never shown as live.
    public double MaxAccuracyMeters { get; set; } = 500;

    // How long the shared list of active buses may be reused between commuter requests.
    public int CacheSeconds { get; set; } = 2;
}

// Live fleet tracking (bus owner). Every threshold can be set in appsettings "FleetTracking".
public class FleetTrackingOptions
{
    // ---- Status ----

    // No position for longer than this while a trip is in progress: "GPS offline" (never shown as "stopped").
    public int OfflineSeconds { get; set; } = 90;

    // The bus must stay within StationaryMeters for this long before it counts as stopped. Shorter halts (a signal, a
    // stop) still show as running, so the status does not flicker.
    public int StoppedMinutes { get; set; } = 3;

    // Movement smaller than this is GPS noise, not driving.
    public double StationaryMeters { get; set; } = 60;

    // A reported speed above this means the bus is moving.
    public double MovingSpeedKmh { get; set; } = 5;

    // A trip this many minutes behind its schedule is "delayed".
    public int DelayMinutes { get; set; } = 10;

    // An arrival estimate needs at least this much driving on the trip so far (km and minutes); with less, none is shown.
    public double EtaMinTravelledKm { get; set; } = 1;
    public int EtaMinMinutes { get; set; } = 5;

    // ---- Route deviation ----

    // Further than this from the route (metres) is off route. The route is the straight lines between its stops, so
    // this leaves room for roads that curve between stops.
    public double DeviationMeters { get; set; } = 500;

    // How many fixes in a row must be off route before an alert is raised (one noisy fix never raises one).
    public int DeviationFixes { get; set; } = 2;

    // Back within this share of DeviationMeters ends the deviation (a margin, so a bus on the edge does not flip).
    public double DeviationReturnRatio { get; set; } = 0.7;

    // ---- Alerts ----

    // GPS offline this long during a trip raises a "GPS offline" alert.
    public int OfflineAlertSeconds { get; set; } = 180;

    // ---- History ----

    // A path point is kept at most every HistoryEverySeconds, or sooner after HistoryEveryMeters of movement.
    public int HistoryEverySeconds { get; set; } = 15;
    public double HistoryEveryMeters { get; set; } = 40;

    // Path points older than this are deleted.
    public int HistoryRetentionDays { get; set; } = 30;

    // ---- Monitor ----

    // How often the background check looks for offline and delayed buses. Tests switch it off and run it by hand.
    public bool MonitorEnabled { get; set; } = true;
    public int MonitorSeconds { get; set; } = 30;
}
