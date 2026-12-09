using Microsoft.EntityFrameworkCore;
using SmartCommute.Server.Models;

namespace SmartCommute.Server.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : DbContext(options)
{
    public DbSet<User> Users => Set<User>();
    public DbSet<UserSession> UserSessions => Set<UserSession>();
    public DbSet<FriendRequest> FriendRequests => Set<FriendRequest>();
    public DbSet<Friendship> Friendships => Set<Friendship>();
    public DbSet<Bus> Buses => Set<Bus>();
    public DbSet<BusStop> BusStops => Set<BusStop>();
    public DbSet<IndividualBus> IndividualBuses => Set<IndividualBus>();
    public DbSet<BusBooking> BusBookings => Set<BusBooking>();
    public DbSet<BusPhoto> BusPhotos => Set<BusPhoto>();
    public DbSet<BusBoarding> BusBoardings => Set<BusBoarding>();
    public DbSet<Wallet> Wallets => Set<Wallet>();
    public DbSet<WalletTransaction> WalletTransactions => Set<WalletTransaction>();
    public DbSet<Offer> Offers => Set<Offer>();
    public DbSet<OfferTransaction> OfferTransactions => Set<OfferTransaction>();
    public DbSet<GpayAccount> GpayAccounts => Set<GpayAccount>();
    public DbSet<GpayTransaction> GpayTransactions => Set<GpayTransaction>();
    public DbSet<Trip> Trips => Set<Trip>();
    public DbSet<FareRecord> Fares => Set<FareRecord>();
    public DbSet<RidePost> RidePosts => Set<RidePost>();
    public DbSet<RideRequest> RideRequests => Set<RideRequest>();
    public DbSet<RideMessage> RideMessages => Set<RideMessage>();
    public DbSet<RideReview> RideReviews => Set<RideReview>();
    public DbSet<RideReport> RideReports => Set<RideReport>();
    public DbSet<UserBlock> UserBlocks => Set<UserBlock>();
    public DbSet<FavoriteBus> FavoriteBuses => Set<FavoriteBus>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<ReviewReply> ReviewReplies => Set<ReviewReply>();
    public DbSet<ReviewReaction> ReviewReactions => Set<ReviewReaction>();
    public DbSet<Rating> Ratings => Set<Rating>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<Chat> Chats => Set<Chat>();
    public DbSet<ChatMessage> ChatMessages => Set<ChatMessage>();
    public DbSet<Verification> Verifications => Set<Verification>();
    public DbSet<VerificationImage> VerificationImages => Set<VerificationImage>();
    public DbSet<PasswordResetRequest> PasswordResetRequests => Set<PasswordResetRequest>();
    public DbSet<PasswordResetCode> PasswordResetCodes => Set<PasswordResetCode>();
    public DbSet<SupportMessage> SupportMessages => Set<SupportMessage>();
    public DbSet<FavoriteCollection> FavoriteCollections => Set<FavoriteCollection>();
    public DbSet<FavoriteCollectionBus> FavoriteCollectionBuses => Set<FavoriteCollectionBus>();
    public DbSet<BusWatchState> BusWatchStates => Set<BusWatchState>();
    public DbSet<BusFareHistory> BusFareHistory => Set<BusFareHistory>();
    public DbSet<BusAvailabilityAlert> BusAvailabilityAlerts => Set<BusAvailabilityAlert>();
    public DbSet<BusReminder> BusReminders => Set<BusReminder>();
    public DbSet<RecentlyViewedBus> RecentlyViewedBuses => Set<RecentlyViewedBus>();
    public DbSet<RewardSettings> RewardSettings => Set<RewardSettings>();
    public DbSet<MembershipTier> MembershipTiers => Set<MembershipTier>();
    public DbSet<UserMembership> UserMemberships => Set<UserMembership>();
    public DbSet<RewardCampaign> RewardCampaigns => Set<RewardCampaign>();
    public DbSet<Coupon> Coupons => Set<Coupon>();
    public DbSet<UserCoupon> UserCoupons => Set<UserCoupon>();
    public DbSet<CouponRedemption> CouponRedemptions => Set<CouponRedemption>();
    public DbSet<TripReward> TripRewards => Set<TripReward>();
    public DbSet<CashbackTransaction> CashbackTransactions => Set<CashbackTransaction>();
    public DbSet<Referral> Referrals => Set<Referral>();
    public DbSet<RewardAuditLog> RewardAuditLogs => Set<RewardAuditLog>();
    public DbSet<LostFound> LostFoundReports => Set<LostFound>();
    public DbSet<LostFoundConversation> LostFoundConversations => Set<LostFoundConversation>();
    public DbSet<LostFoundMessage> LostFoundMessages => Set<LostFoundMessage>();
    public DbSet<LostFoundMessageReaction> LostFoundMessageReactions => Set<LostFoundMessageReaction>();
    public DbSet<Complaint> Complaints => Set<Complaint>();
    public DbSet<ComplaintEvidence> ComplaintEvidence => Set<ComplaintEvidence>();
    public DbSet<ComplaintHistory> ComplaintHistory => Set<ComplaintHistory>();
    public DbSet<BusCrowdReport> BusCrowdReports => Set<BusCrowdReport>();
    public DbSet<DriverProfile> DriverProfiles => Set<DriverProfile>();
    public DbSet<TransportOwner> TransportOwners => Set<TransportOwner>();
    public DbSet<TransportOwnerDocument> TransportOwnerDocuments => Set<TransportOwnerDocument>();
    public DbSet<TransportOwnerVerificationHistory> TransportOwnerVerificationHistory => Set<TransportOwnerVerificationHistory>();
    public DbSet<OwnerBus> OwnerBuses => Set<OwnerBus>();
    public DbSet<OwnerBusDocument> OwnerBusDocuments => Set<OwnerBusDocument>();
    public DbSet<DriverDocument> DriverDocuments => Set<DriverDocument>();
    public DbSet<DriverVerificationHistory> DriverVerificationHistory => Set<DriverVerificationHistory>();
    public DbSet<DriverBusAssignment> DriverBusAssignments => Set<DriverBusAssignment>();
    public DbSet<DriverTrip> DriverTrips => Set<DriverTrip>();
    public DbSet<DriverWorkingStatus> DriverWorkingStatuses => Set<DriverWorkingStatus>();
    public DbSet<DriverStatusHistory> DriverStatusHistory => Set<DriverStatusHistory>();
    public DbSet<LiveLocation> LiveLocations => Set<LiveLocation>();
    // Live fleet tracking (bus owner): the path of fleet buses and the owner's alerts.
    public DbSet<BusLocationPoint> BusLocationPoints => Set<BusLocationPoint>();
    public DbSet<FleetAlert> FleetAlerts => Set<FleetAlert>();
    public DbSet<StoredFile> StoredFiles => Set<StoredFile>();
    public DbSet<FuelExpense> FuelExpenses => Set<FuelExpense>();
    public DbSet<OperatingExpense> OperatingExpenses => Set<OperatingExpense>();
    public DbSet<RevenueEntry> RevenueEntries => Set<RevenueEntry>();
    public DbSet<TravelPreference> TravelPreferences => Set<TravelPreference>();
    public DbSet<RouteSuggestion> RouteSuggestions => Set<RouteSuggestion>();
    public DbSet<RouteSuggestionStop> RouteSuggestionStops => Set<RouteSuggestionStop>();
    public DbSet<BoardingSession> BoardingSessions => Set<BoardingSession>();
    public DbSet<BoardingReport> BoardingReports => Set<BoardingReport>();
    public DbSet<StopBoardingStats> StopBoardingStats => Set<StopBoardingStats>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<decimal>().HavePrecision(12, 2);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        // Fuel & expense management (bus owner). Money is numeric(12,2); every list is read per company and date, and
        // per bus and date. Deleting a bus row never happens (buses are soft-deleted), so Restrict keeps the money safe.
        b.Entity<FuelExpense>(e =>
        {
            e.ToTable("fuel_expenses", t =>
            {
                t.HasCheckConstraint("ck_fuel_expenses_fuel_type", "fuel_type IN ('DIESEL','CNG','PETROL','OTHER')");
                t.HasCheckConstraint("ck_fuel_expenses_unit", "unit IN ('LITRE','CUBIC_METRE')");
                t.HasCheckConstraint("ck_fuel_expenses_positive", "quantity > 0 AND unit_price > 0 AND total_amount > 0");
            });
            e.Property(x => x.FuelType).HasMaxLength(10);
            e.Property(x => x.Unit).HasMaxLength(12);
            e.Property(x => x.Quantity).HasPrecision(10, 2);
            e.Property(x => x.UnitPrice).HasPrecision(10, 2);
            e.Property(x => x.TotalAmount).HasPrecision(12, 2);
            e.Property(x => x.StationName).HasMaxLength(120);
            e.Property(x => x.Notes).HasMaxLength(500);
            e.Property(x => x.ReceiptKey).HasMaxLength(64);
            e.Property(x => x.ReceiptContentType).HasMaxLength(40);
            e.HasOne(x => x.TransportOwner).WithMany().HasForeignKey(x => x.TransportOwnerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.OwnerBus).WithMany().HasForeignKey(x => x.OwnerBusId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.TransportOwnerId, x.PurchasedAt });
            e.HasIndex(x => new { x.OwnerBusId, x.PurchasedAt });
            e.HasIndex(x => x.TripId);
        });
        b.Entity<OperatingExpense>(e =>
        {
            e.ToTable("operating_expenses", t =>
            {
                t.HasCheckConstraint("ck_operating_expenses_category", "category IN ('DRIVER','HELPER','TOLL','MAINTENANCE','PARKING','FOOD','OTHER')");
                t.HasCheckConstraint("ck_operating_expenses_positive", "amount > 0");
            });
            e.Property(x => x.Category).HasMaxLength(12);
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.Description).HasMaxLength(500);
            e.Property(x => x.ReceiptKey).HasMaxLength(64);
            e.Property(x => x.ReceiptContentType).HasMaxLength(40);
            e.HasOne(x => x.TransportOwner).WithMany().HasForeignKey(x => x.TransportOwnerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.OwnerBus).WithMany().HasForeignKey(x => x.OwnerBusId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.TransportOwnerId, x.SpentOn });
            e.HasIndex(x => new { x.OwnerBusId, x.SpentOn });
            e.HasIndex(x => x.TripId);
        });
        b.Entity<RevenueEntry>(e =>
        {
            e.ToTable("revenue_entries", t =>
            {
                t.HasCheckConstraint("ck_revenue_entries_source", "source IN ('TICKET_CASH','CONTRACT','OTHER')");
                t.HasCheckConstraint("ck_revenue_entries_positive", "amount > 0");
            });
            e.Property(x => x.Source).HasMaxLength(12);
            e.Property(x => x.Amount).HasPrecision(12, 2);
            e.Property(x => x.Description).HasMaxLength(500);
            e.HasOne(x => x.TransportOwner).WithMany().HasForeignKey(x => x.TransportOwnerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.OwnerBus).WithMany().HasForeignKey(x => x.OwnerBusId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.TransportOwnerId, x.ReceivedOn });
            e.HasIndex(x => new { x.OwnerBusId, x.ReceivedOn });
            e.HasIndex(x => x.TripId);
        });

        // Database copies of uploaded files (FileVault): looked up only by key.
        b.Entity<StoredFile>(e =>
        {
            e.ToTable("stored_files");
            e.HasKey(f => f.Key);
            e.Property(f => f.Key).HasMaxLength(64);
            e.Property(f => f.ContentType).HasMaxLength(40);
        });

        b.Entity<User>(e =>
        {
            e.HasIndex(x => x.Email).IsUnique();
            e.HasIndex(x => x.FriendCode).IsUnique();
            e.HasIndex(x => x.ReferralCode).IsUnique().HasFilter("referral_code IS NOT NULL");
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_users_role", "role IN ('commuter', 'driver', 'admin', 'bus_owner')");
                t.HasCheckConstraint("ck_users_friend_code_format", "friend_code ~ '^[A-Z0-9]{5}$'");
            });
        });

        b.Entity<UserSession>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.ExpiresAt });
        });

        b.Entity<FriendRequest>(e =>
        {
            e.HasOne(x => x.FromUser).WithMany().HasForeignKey(x => x.FromUserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.ToUser).WithMany().HasForeignKey(x => x.ToUserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ToUserId, x.Status });
            e.HasIndex(x => new { x.FromUserId, x.Status });
            // At most one pending request per pair in either direction is enforced by the expression index
            // ix_friend_requests_one_pending_per_pair, created in the AddFriendRequestFlow migration.
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_friend_requests_not_self", "from_user_id <> to_user_id");
                t.HasCheckConstraint("ck_friend_requests_status", "status IN ('pending', 'accepted', 'rejected')");
            });
        });

        b.Entity<Friendship>(e =>
        {
            e.HasKey(x => new { x.User1Id, x.User2Id });
            e.HasOne(x => x.User1).WithMany().HasForeignKey(x => x.User1Id).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.User2).WithMany().HasForeignKey(x => x.User2Id).OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t => t.HasCheckConstraint("ck_friendships_ordered_pair", "user1id < user2id"));
        });

        b.Entity<Bus>(e =>
        {
            // The route number identifies a route, so the seeder can tell which starter routes already exist.
            e.HasIndex(x => x.RouteNumber).IsUnique();
            e.HasMany(x => x.Stops).WithOne(x => x.Bus).HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.IndividualBuses).WithOne(x => x.Bus).HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<BusStop>(e =>
        {
            e.HasIndex(x => new { x.BusId, x.Order }).IsUnique();
            e.HasIndex(x => x.Name);
        });

        b.Entity<IndividualBus>(e =>
        {
            e.HasIndex(x => x.BusCode).IsUnique();
            e.Property(x => x.Version).IsRowVersion();
            // Reserved pickup seats never go negative; the service also keeps them within capacity.
            e.ToTable(t => t.HasCheckConstraint("ck_individual_buses_reserved_seats", "reserved_seats >= 0"));
        });

        b.Entity<BusBooking>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            // One active booking (pending, accepted or boarded) per passenger, enforced by the database.
            e.HasIndex(x => x.PassengerId).IsUnique().HasFilter("status IN ('PENDING','ACCEPTED','BOARDED')")
                .HasDatabaseName("ix_bus_bookings_one_active_per_passenger");
            e.HasIndex(x => new { x.PassengerId, x.CreatedAt });
            e.HasIndex(x => new { x.IndividualBusId, x.Status });
            e.HasIndex(x => new { x.Status, x.ExpiresAt });
            // Demand analytics: requests by time, by pickup checkpoint and by route.
            e.HasIndex(x => x.CreatedAt).HasDatabaseName("ix_bus_bookings_created_at");
            e.HasIndex(x => new { x.BusId, x.CreatedAt });
            e.HasIndex(x => x.PaymentConfirmedAt);
            e.HasOne(x => x.Passenger).WithMany().HasForeignKey(x => x.PassengerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.IndividualBus).WithMany().HasForeignKey(x => x.IndividualBusId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Restrict);
            e.Property(x => x.Fare).HasPrecision(10, 2);
            e.Property(x => x.Version).IsRowVersion();
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_bus_bookings_status", "status IN ('PENDING','ACCEPTED','BOARDED','COMPLETED','REJECTED','CANCELLED','EXPIRED')");
                t.HasCheckConstraint("ck_bus_bookings_payment_status", "payment_status IN ('PENDING','PAID')");
                t.HasCheckConstraint("ck_bus_bookings_payment_method", "payment_method = 'CASH'");
                t.HasCheckConstraint("ck_bus_bookings_fare", "fare >= 0");
                t.HasCheckConstraint("ck_bus_bookings_direction", "pickup_order <> destination_order");
            });
        });

        b.Entity<BusBoarding>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.EndedAt });
        });

        b.Entity<Wallet>(e =>
        {
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasOne(x => x.User).WithOne(u => u.Wallet).HasForeignKey<Wallet>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Version).IsRowVersion();
            // The database itself refuses a negative balance, whatever code path tries to write one.
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_wallets_balance_not_negative", "balance >= 0");
                t.HasCheckConstraint("ck_wallets_gems_not_negative", "gems >= 0");
            });
        });

        b.Entity<WalletTransaction>(e =>
        {
            e.HasIndex(x => new { x.WalletId, x.CreatedAt });
            e.HasIndex(x => x.TripId).IsUnique().HasFilter("trip_id IS NOT NULL");
        });

        b.Entity<Offer>(e =>
        {
            e.HasIndex(x => x.UserId).IsUnique();
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_offers_cashback_not_negative", "cashback >= 0");
                t.HasCheckConstraint("ck_offers_coupon_not_negative", "coupon >= 0");
                t.HasCheckConstraint("ck_offers_discount_not_negative", "discount >= 0");
            });
        });

        b.Entity<OfferTransaction>(e =>
        {
            e.HasOne(x => x.Offer).WithMany().HasForeignKey(x => x.OfferId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.WalletTransaction).WithMany().HasForeignKey(x => x.WalletTransactionId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => new { x.UserId, x.Reference }).IsUnique().HasFilter("reference IS NOT NULL")
                .HasDatabaseName("ix_offer_transactions_one_per_reference");
            e.HasIndex(x => new { x.TripId, x.Kind }).IsUnique().HasFilter("trip_id IS NOT NULL")
                .HasDatabaseName("ix_offer_transactions_one_kind_per_trip");
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_offer_transactions_kind", "kind IN ('cashback', 'coupon', 'discount')");
                t.HasCheckConstraint("ck_offer_transactions_reason", "reason IN ('welcome', 'opening', 'granted', 'adjusted', 'redeemed', 'trip', 'earned', 'first-trip', 'referral', 'expired')");
            });
        });

        b.Entity<GpayAccount>(e =>
        {
            e.HasIndex(x => x.UserId).IsUnique();
            e.Property(x => x.Version).IsRowVersion();
            e.ToTable(t => t.HasCheckConstraint("ck_gpay_accounts_balance_not_negative", "balance >= 0"));
        });

        b.Entity<GpayTransaction>(e =>
        {
            e.HasOne(x => x.Account).WithMany().HasForeignKey(x => x.AccountId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.WalletTransaction).WithMany().HasForeignKey(x => x.WalletTransactionId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            // A trip's fare is paid with GPay at most once.
            e.HasIndex(x => x.TripId).IsUnique().HasFilter("trip_id IS NOT NULL").HasDatabaseName("ix_gpay_transactions_one_per_trip");
            e.HasIndex(x => new { x.UserId, x.Reference }).IsUnique().HasFilter("reference IS NOT NULL")
                .HasDatabaseName("ix_gpay_transactions_one_per_reference");
            e.ToTable(t => t.HasCheckConstraint("ck_gpay_transactions_type",
                "type IN ('opening', 'wallet-recharge', 'trip-payment', 'payment', 'top-up')"));
        });

        b.Entity<Trip>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            // Demand analytics count boardings by time (and stop / route) without scanning every trip.
            e.HasIndex(x => x.CreatedAt).HasDatabaseName("ix_trips_created_at");
            // A rider has at most one active trip; the database enforces it even under simultaneous requests.
            e.HasIndex(x => x.UserId).IsUnique().HasFilter("status = 'active'").HasDatabaseName("ix_trips_one_active_per_user");
            e.HasOne(x => x.IndividualBus).WithMany().HasForeignKey(x => x.IndividualBusId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Version).IsRowVersion();
        });

        b.Entity<FareRecord>(e =>
        {
            e.HasIndex(x => new { x.Source, x.Destination });
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
        });

        b.Entity<RidePost>(e =>
        {
            e.HasMany(x => x.Requests).WithOne(x => x.RidePost).HasForeignKey(x => x.RidePostId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.CostPerPerson).HasPrecision(10, 2);
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            // The open-rides list: only open, undeleted posts, newest first.
            e.HasIndex(x => x.CreatedAt).HasFilter("status = 'active' AND deleted_at IS NULL").HasDatabaseName("ix_ride_posts_open");
            // RideLifecycle's expiry and reminder checks: live rides by departure.
            e.HasIndex(x => x.DepartureAt).HasFilter("status IN ('active', 'full') AND deleted_at IS NULL").HasDatabaseName("ix_ride_posts_live_departure");
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_ride_posts_status", "status IN ('active', 'full', 'completed', 'cancelled', 'expired')");
                t.HasCheckConstraint("ck_ride_posts_gender_preference", "gender_preference IN ('Any', 'Male', 'Female')");
                t.HasCheckConstraint("ck_ride_posts_max_participants", "max_participants BETWEEN 2 AND 20");
                t.HasCheckConstraint("ck_ride_posts_vehicle_type", "vehicle_type IN ('Car', 'Bike', 'CNG', 'Other')");
                t.HasCheckConstraint("ck_ride_posts_contact_preference", "contact_preference IN ('chat', 'phone', 'both')");
                t.HasCheckConstraint("ck_ride_posts_cost", "cost_per_person IS NULL OR cost_per_person >= 0");
            });
        });

        b.Entity<RideRequest>(e =>
        {
            e.HasOne(x => x.Requester).WithMany().HasForeignKey(x => x.RequesterId).OnDelete(DeleteBehavior.Cascade);
            // One live (pending or approved) request per rider per ride. A rider who was rejected or who cancelled
            // may ask again, which adds a new row, so those rows are left out of the uniqueness.
            e.HasIndex(x => new { x.RidePostId, x.RequesterId }).IsUnique().HasFilter("status IN ('pending', 'accepted')")
                .HasDatabaseName("ix_ride_requests_one_live_per_rider");
            e.HasIndex(x => new { x.RequesterId, x.CreatedAt });
            e.ToTable(t => t.HasCheckConstraint("ck_ride_requests_status", "status IN ('pending', 'accepted', 'rejected', 'cancelled')"));
        });

        b.Entity<RideMessage>(e =>
        {
            e.HasOne(x => x.RidePost).WithMany().HasForeignKey(x => x.RidePostId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Sender).WithMany().HasForeignKey(x => x.SenderId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.RidePostId, x.CreatedAt });
        });

        b.Entity<RideReview>(e =>
        {
            e.HasOne(x => x.RidePost).WithMany().HasForeignKey(x => x.RidePostId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Reviewer).WithMany().HasForeignKey(x => x.ReviewerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.ReviewedUser).WithMany().HasForeignKey(x => x.ReviewedUserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.RidePostId, x.ReviewerId, x.ReviewedUserId }).IsUnique();
            e.HasIndex(x => new { x.ReviewedUserId, x.CreatedAt });
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_ride_reviews_rating", "rating BETWEEN 1 AND 5");
                t.HasCheckConstraint("ck_ride_reviews_not_self", "reviewer_id <> reviewed_user_id");
            });
        });

        b.Entity<RideReport>(e =>
        {
            e.HasOne(x => x.RidePost).WithMany().HasForeignKey(x => x.RidePostId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Reporter).WithMany().HasForeignKey(x => x.ReporterId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.ReportedUser).WithMany().HasForeignKey(x => x.ReportedUserId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasIndex(x => new { x.ReporterId, x.CreatedAt });
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_ride_reports_status", "status IN ('open', 'reviewed', 'dismissed')");
                t.HasCheckConstraint("ck_ride_reports_target", "ride_post_id IS NOT NULL OR reported_user_id IS NOT NULL");
            });
        });

        b.Entity<UserBlock>(e =>
        {
            e.HasOne(x => x.Blocker).WithMany().HasForeignKey(x => x.BlockerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Blocked).WithMany().HasForeignKey(x => x.BlockedId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.BlockerId, x.BlockedId }).IsUnique();
            e.HasIndex(x => x.BlockedId);
            e.ToTable(t => t.HasCheckConstraint("ck_user_blocks_not_self", "blocker_id <> blocked_id"));
        });

        b.Entity<FavoriteBus>(e => e.HasIndex(x => new { x.UserId, x.BusId }).IsUnique());

        // ---- Smart Favourite Bus module ----
        b.Entity<FavoriteCollection>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.Name }).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("ck_favorite_collections_name", "length(btrim(name)) > 0"));
        });

        b.Entity<FavoriteCollectionBus>(e =>
        {
            e.HasKey(x => new { x.CollectionId, x.FavoriteBusId });
            e.HasOne(x => x.Collection).WithMany(c => c.Buses).HasForeignKey(x => x.CollectionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.FavoriteBus).WithMany().HasForeignKey(x => x.FavoriteBusId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.FavoriteBusId);
        });

        b.Entity<BusWatchState>(e =>
        {
            e.HasKey(x => x.BusId);
            e.HasOne(x => x.Bus).WithOne().HasForeignKey<BusWatchState>(x => x.BusId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<BusFareHistory>(e =>
        {
            e.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.BusId, x.RecordedAt });
        });

        b.Entity<BusAvailabilityAlert>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.BusId, x.FromStop, x.ToStop }).IsUnique();
            e.HasIndex(x => x.IsActive);
        });

        b.Entity<BusReminder>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.DepartureAt });
            // The monitor's query: enabled reminders not sent yet.
            e.HasIndex(x => x.DepartureAt).HasFilter("is_enabled AND sent_at IS NULL").HasDatabaseName("ix_bus_reminders_due");
            e.ToTable(t => t.HasCheckConstraint("ck_bus_reminders_lead_minutes", "lead_minutes IN (15, 30, 60)"));
        });

        b.Entity<RecentlyViewedBus>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.BusId }).IsUnique();
            e.HasIndex(x => new { x.UserId, x.ViewedAt });
        });

        b.Entity<Review>(e =>
        {
            e.HasMany(x => x.Replies).WithOne(x => x.Review).HasForeignKey(x => x.ReviewId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.BusId, x.CreatedAt });
            // The rating summary only reads rated reviews.
            e.HasIndex(x => new { x.BusId, x.Rating }).HasFilter("rating IS NOT NULL").HasDatabaseName("ix_reviews_rated");
            e.ToTable(t => t.HasCheckConstraint("ck_reviews_rating_range", "rating IS NULL OR rating BETWEEN 1 AND 5"));
        });

        b.Entity<ReviewReply>(e => e.HasIndex(x => new { x.ReviewId, x.CreatedAt }));

        b.Entity<ReviewReaction>(e =>
        {
            e.HasKey(x => new { x.ReviewId, x.UserId });
            e.HasOne(x => x.Review).WithMany().HasForeignKey(x => x.ReviewId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Rating>(e => e.HasIndex(x => new { x.BusId, x.UserId }).IsUnique());

        b.Entity<Notification>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            // Deleting the sender's account keeps the alerts they sent, just without the link to them.
            e.HasOne(x => x.Sender).WithMany().HasForeignKey(x => x.SenderId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.UserId, x.IsRead, x.CreatedAt });
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.ToTable(t => t.HasCheckConstraint("ck_notifications_category",
                "category IN ('general', 'account', 'friend', 'ride', 'reward', 'sos', 'bus-favourite', 'bus-fare', 'bus-availability', 'bus-reminder', 'bus-route', 'booking', 'boarding')"));
        });

        b.Entity<Chat>(e =>
        {
            e.HasIndex(x => new { x.User1Id, x.User2Id }).IsUnique();
            e.HasOne(x => x.User1).WithMany().HasForeignKey(x => x.User1Id).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.User2).WithMany().HasForeignKey(x => x.User2Id).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Messages).WithOne(x => x.Chat).HasForeignKey(x => x.ChatId).OnDelete(DeleteBehavior.Cascade);
            e.ToTable(t => t.HasCheckConstraint("ck_chats_ordered_pair", "user1id < user2id"));
        });

        b.Entity<ChatMessage>(e =>
        {
            e.HasOne(x => x.Sender).WithMany().HasForeignKey(x => x.SenderId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ChatId, x.CreatedAt });
            // Unread counts only look at unread rows, so they stay fast however long a conversation gets.
            e.HasIndex(x => new { x.ChatId, x.SenderId }).HasFilter("read = false").HasDatabaseName("ix_chat_messages_unread");
            e.ToTable(t => t.HasCheckConstraint("ck_chat_messages_text_not_blank", @"text ~ '\S'"));
        });

        b.Entity<Verification>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            // One submission waiting for review per user at a time.
            e.HasIndex(x => x.UserId).IsUnique().HasFilter("status = 'hold'").HasDatabaseName("ix_verifications_one_pending_per_user");
            // An uploaded image backs one submission only.
            e.HasIndex(x => x.ImageId).IsUnique().HasFilter("image_id IS NOT NULL");
            e.HasOne(x => x.Image).WithMany().HasForeignKey(x => x.ImageId).OnDelete(DeleteBehavior.SetNull);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_verifications_status", "status IN ('hold', 'approved', 'rejected')");
                t.HasCheckConstraint("ck_verifications_document_type", "document_type IN ('student_pass', 'nid')");
            });
        });

        b.Entity<BusPhoto>(e =>
        {
            e.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.UploadedBy).WithMany().HasForeignKey(x => x.UploadedById).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.BusId).IsUnique();
            e.HasIndex(x => x.StorageKey).IsUnique();
        });

        b.Entity<VerificationImage>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => x.StorageKey).IsUnique();
        });

        b.Entity<PasswordResetRequest>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.HandledBy).WithMany().HasForeignKey(x => x.HandledById).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            // One request waiting for an admin per user at a time.
            e.HasIndex(x => x.UserId).IsUnique().HasFilter("status = 'pending'").HasDatabaseName("ix_password_reset_requests_one_pending_per_user");
            e.ToTable(t => t.HasCheckConstraint("ck_password_reset_requests_status",
                "status IN ('pending', 'sent', 'completed', 'dismissed')"));
        });

        b.Entity<PasswordResetCode>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => new { x.RequestIp, x.CreatedAt });
        });

        b.Entity<SupportMessage>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            // Deleting an admin's account keeps their replies, just without the link to them.
            e.HasOne(x => x.Sender).WithMany().HasForeignKey(x => x.SenderId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            // Unread counts only look at unread rows.
            e.HasIndex(x => new { x.UserId, x.FromAdmin }).HasFilter("read_at IS NULL").HasDatabaseName("ix_support_messages_unread");
            e.ToTable(t => t.HasCheckConstraint("ck_support_messages_text_not_blank", @"text ~ '\S'"));
        });

        ConfigurePromotions(b);

        // F18: complaints. Deleting a route keeps its complaints (with the copied bus name); deleting an account
        // deletes its complaints.
        b.Entity<Complaint>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasIndex(x => x.BusId);
            e.HasIndex(x => x.CreatedAt);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_complaints_status", "status IN ('PENDING', 'REVIEWING', 'RESOLVED', 'REJECTED')");
                t.HasCheckConstraint("ck_complaints_text", @"subject ~ '\S' AND description ~ '\S'");
            });
        });

        b.Entity<ComplaintEvidence>(e =>
        {
            e.HasOne(x => x.Complaint).WithMany(c => c.Evidence).HasForeignKey(x => x.ComplaintId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.ComplaintId);
        });

        b.Entity<ComplaintHistory>(e =>
        {
            e.HasOne(x => x.Complaint).WithMany(c => c.History).HasForeignKey(x => x.ComplaintId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Actor).WithMany().HasForeignKey(x => x.ActorId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.ComplaintId, x.CreatedAt });
        });

        // F19: crowd and seat reports. Deleting an account, a route or a stop deletes the reports about it.
        b.Entity<BusCrowdReport>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.BusStop).WithMany().HasForeignKey(x => x.BusStopId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.ObservationDateTime);
            e.HasIndex(x => new { x.BusId, x.ObservationDateTime });
            e.HasIndex(x => new { x.BusStopId, x.ObservationDateTime });
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => x.BusName);
            e.HasIndex(x => new { x.UserId, x.BusId, x.BusStopId, x.ObservationSlot }).IsUnique()
                .HasDatabaseName("ix_bus_crowd_reports_one_per_sighting");
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_bus_crowd_reports_crowd_level", "crowd_level IN ('LOW', 'MEDIUM', 'HIGH')");
                t.HasCheckConstraint("ck_bus_crowd_reports_seat_availability", "seat_availability IN ('AVAILABLE', 'LIMITED', 'NO_SEATS')");
                t.HasCheckConstraint("ck_bus_crowd_reports_direction", "travel_direction IN ('FORWARD', 'RETURN')");
                t.HasCheckConstraint("ck_bus_crowd_reports_seat_count", "available_seat_count IS NULL OR available_seat_count BETWEEN 0 AND 100");
                t.HasCheckConstraint("ck_bus_crowd_reports_standing_count", "standing_passenger_count IS NULL OR standing_passenger_count BETWEEN 0 AND 200");
                t.HasCheckConstraint("ck_bus_crowd_reports_no_seats", "seat_availability <> 'NO_SEATS' OR available_seat_count IS NULL OR available_seat_count = 0");
            });
        });

        // F17: Lost & Found. Deleting an account deletes its reports.
        b.Entity<LostFound>(e =>
        {
            e.ToTable("lost_found_reports", t =>
            {
                t.HasCheckConstraint("ck_lost_found_reports_type", "report_type IN ('lost', 'found')");
                t.HasCheckConstraint("ck_lost_found_reports_status", "status IN ('open', 'under-review', 'resolved', 'closed')");
                t.HasCheckConstraint("ck_lost_found_reports_text", @"item_name ~ '\S' AND description ~ '\S' AND contact_information ~ '\S'");
            });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => new { x.ReportType, x.Status, x.CreatedAt });
            e.HasIndex(x => x.Category);
        });

        // One conversation per report and person; deleting the report deletes its conversations and messages.
        b.Entity<LostFoundConversation>(e =>
        {
            e.HasOne(x => x.Report).WithMany().HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.OtherUser).WithMany().HasForeignKey(x => x.OtherUserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ReportId, x.OtherUserId }).IsUnique();
            e.HasIndex(x => new { x.OwnerId, x.LastMessageAt });
            e.HasIndex(x => new { x.OtherUserId, x.LastMessageAt });
            e.ToTable(t => t.HasCheckConstraint("ck_lost_found_conversations_not_self", "owner_id <> other_user_id"));
        });

        b.Entity<LostFoundMessage>(e =>
        {
            e.HasOne(x => x.Conversation).WithMany(c => c.Messages).HasForeignKey(x => x.ConversationId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.ConversationId, x.CreatedAt });
            // A message has words, a picture, or both.
            e.ToTable(t => t.HasCheckConstraint("ck_lost_found_messages_text", @"text ~ '\S' OR image_key IS NOT NULL"));
        });

        b.Entity<LostFoundMessageReaction>(e =>
        {
            e.HasOne(x => x.Message).WithMany(m => m.Reactions).HasForeignKey(x => x.MessageId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.MessageId, x.UserId }).IsUnique();
        });
    }

    // F15: rewards. The database itself enforces the limits that concurrent requests could otherwise break: a
    // coupon's redemption count can never pass its limit, a campaign can never spend past its budget, and the unique
    // keys stop the same reward from being issued or redeemed twice.
    private static void ConfigurePromotions(ModelBuilder b)
    {
        b.Entity<RewardSettings>(e =>
        {
            e.ToTable("reward_settings", t =>
            {
                t.HasCheckConstraint("ck_reward_settings_single_row", "id = 1");
                t.HasCheckConstraint("ck_reward_settings_values",
                    "cashback_percent BETWEEN 0 AND 100 AND cashback_fixed >= 0 AND cashback_min_fare >= 0 AND cashback_max_per_trip >= 0 " +
                    "AND cashback_max_per_user_monthly >= 0 AND cashback_expiry_days >= 0 AND new_user_days >= 0 AND first_trip_cashback >= 0 " +
                    "AND referrer_reward >= 0 AND referred_reward >= 0 AND referral_apply_days >= 0 AND max_referral_rewards_per_month >= 0");
            });
            e.Property(x => x.Id).ValueGeneratedNever();
            e.Property(x => x.Version).IsRowVersion();
        });

        b.Entity<MembershipTier>(e =>
        {
            e.HasKey(x => x.Code);
            e.HasIndex(x => x.Rank).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("ck_membership_tiers_values",
                "min_trips >= 0 AND min_spend >= 0 AND extra_cashback_percent BETWEEN 0 AND 100 AND extra_cap_per_trip >= 0 AND extra_monthly_cap >= 0"));
        });

        b.Entity<UserMembership>(e =>
        {
            e.HasKey(x => x.UserId);
            e.HasOne(x => x.User).WithOne().HasForeignKey<UserMembership>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.TierCode);
        });

        b.Entity<RewardCampaign>(e =>
        {
            e.HasIndex(x => new { x.Status, x.EndsAt });
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_reward_campaigns_type", "type IN ('cashback', 'weekend', 'first-trip', 'festival', 'welcome', 'tier-exclusive')");
                t.HasCheckConstraint("ck_reward_campaigns_status", "status IN ('active', 'paused', 'expired')");
                t.HasCheckConstraint("ck_reward_campaigns_dates", "ends_at > starts_at");
                t.HasCheckConstraint("ck_reward_campaigns_values",
                    "cashback_percent BETWEEN 0 AND 100 AND cashback_fixed >= 0 AND min_fare >= 0 AND (max_cashback_per_trip IS NULL OR max_cashback_per_trip >= 0)");
                t.HasCheckConstraint("ck_reward_campaigns_budget", "spent >= 0 AND (budget IS NULL OR spent <= budget)");
                t.HasCheckConstraint("ck_reward_campaigns_redemptions", "redemptions >= 0 AND (max_redemptions IS NULL OR redemptions <= max_redemptions)");
            });
        });

        b.Entity<Coupon>(e =>
        {
            e.HasIndex(x => x.Code).IsUnique();
            e.HasIndex(x => new { x.IsActive, x.ExpiresAt });
            e.HasOne(x => x.Campaign).WithMany().HasForeignKey(x => x.CampaignId).OnDelete(DeleteBehavior.SetNull);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_coupons_code_format", "code ~ '^[A-Z0-9_-]{3,30}$'");
                t.HasCheckConstraint("ck_coupons_type", "type IN ('welcome', 'first-trip', 'weekend', 'seasonal', 'referral', 'fixed', 'percentage', 'campaign')");
                t.HasCheckConstraint("ck_coupons_discount_type", "discount_type IN ('fixed', 'percent')");
                t.HasCheckConstraint("ck_coupons_audience", "audience IN ('all', 'new-users', 'assigned')");
                t.HasCheckConstraint("ck_coupons_values",
                    "discount_value > 0 AND (discount_type <> 'percent' OR discount_value <= 100) AND min_fare >= 0 AND (max_discount IS NULL OR max_discount > 0)");
                t.HasCheckConstraint("ck_coupons_limits",
                    "per_user_limit >= 1 AND redemption_count >= 0 AND (total_limit IS NULL OR (total_limit >= 1 AND redemption_count <= total_limit))");
                t.HasCheckConstraint("ck_coupons_dates", "expires_at IS NULL OR expires_at > starts_at");
            });
        });

        b.Entity<UserCoupon>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Coupon).WithMany().HasForeignKey(x => x.CouponId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.Reference }).IsUnique();
            e.HasIndex(x => new { x.UserId, x.CouponId });
            e.HasIndex(x => x.ExpiresAt).HasFilter("used_at IS NULL");
        });

        b.Entity<CouponRedemption>(e =>
        {
            e.HasOne(x => x.Coupon).WithMany().HasForeignKey(x => x.CouponId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.TripId, x.CouponId }).IsUnique().HasDatabaseName("ix_coupon_redemptions_one_per_trip");
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => new { x.CouponId, x.UserId });
            e.HasIndex(x => new { x.UserId, x.Reference }).IsUnique().HasFilter("reference IS NOT NULL")
                .HasDatabaseName("ix_coupon_redemptions_one_per_reference");
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_coupon_redemptions_mode", "mode IN ('wallet', 'gpay')");
                t.HasCheckConstraint("ck_coupon_redemptions_amounts", "discount > 0 AND final_fare >= 0 AND discount <= fare");
            });
        });

        b.Entity<TripReward>(e =>
        {
            e.HasKey(x => x.TripId);
            e.HasOne(x => x.Trip).WithOne().HasForeignKey<TripReward>(x => x.TripId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.Eligible });
            e.ToTable(t => t.HasCheckConstraint("ck_trip_rewards_cashback", "cashback >= 0"));
        });

        b.Entity<CashbackTransaction>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.EventKey).IsUnique().HasFilter("event_key IS NOT NULL").HasDatabaseName("ix_cashback_transactions_one_per_event");
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            // The expiry sweep only looks at lots with something left.
            e.HasIndex(x => x.ExpiresAt).HasFilter("remaining > 0").HasDatabaseName("ix_cashback_transactions_open_lots");
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_cashback_transactions_source", "source IN ('trip', 'first-trip', 'referral', 'redeemed', 'expired')");
                t.HasCheckConstraint("ck_cashback_transactions_remaining", "remaining >= 0 AND (amount <= 0 OR remaining <= amount) AND (amount > 0 OR remaining = 0)");
            });
        });

        b.Entity<Referral>(e =>
        {
            e.HasOne(x => x.Referrer).WithMany().HasForeignKey(x => x.ReferrerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.ReferredUser).WithMany().HasForeignKey(x => x.ReferredUserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.ReferredUserId).IsUnique();
            e.HasIndex(x => new { x.ReferrerId, x.Status });
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_referrals_not_self", "referrer_id <> referred_user_id");
                t.HasCheckConstraint("ck_referrals_status", "status IN ('pending', 'qualified', 'rewarded', 'rejected')");
            });
        });

        b.Entity<RewardAuditLog>(e =>
        {
            e.HasIndex(x => x.CreatedAt);
            e.HasIndex(x => new { x.Action, x.CreatedAt });
        });

        // F21: driver registration and verification. One profile per driver account; deleting the account deletes
        // its profile, documents, history and assignments. The same licence or NID cannot be used twice.
        b.Entity<DriverProfile>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.ClaimedBus).WithMany().HasForeignKey(x => x.ClaimedBusId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasIndex(x => x.LicenseNumberHash).IsUnique();
            e.HasIndex(x => x.NidNumberHash).IsUnique();
            e.HasIndex(x => new { x.VerificationStatus, x.SubmittedAt });
            e.HasIndex(x => x.SubmittedAt);
            e.Ignore(x => x.ApplicationCode);
            e.Ignore(x => x.RequestedFields);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_driver_profiles_verification_status",
                    "verification_status IN ('PENDING', 'UNDER_REVIEW', 'APPROVED', 'REJECTED', 'RESUBMISSION_REQUIRED')");
                t.HasCheckConstraint("ck_driver_profiles_account_status", "account_status IN ('PENDING_VERIFICATION', 'ACTIVE', 'REJECTED')");
                t.HasCheckConstraint("ck_driver_profiles_experience", "driving_experience_years BETWEEN 0 AND 60");
                t.HasCheckConstraint("ck_driver_profiles_license_type", "license_type IN ('Professional', 'Heavy Vehicle', 'Other')");
                t.HasCheckConstraint("ck_driver_profiles_employment_type", "employment_type IN ('Full-time', 'Part-time', 'Contractual', 'Self-employed')");
            });
        });

        // Bus owner registration. One organisation per bus owner account; deleting the account deletes it, its
        // documents and history. The same registration number, trade licence number or representative NID cannot be
        // registered twice.
        b.Entity<TransportOwner>(e =>
        {
            e.ToTable("transport_owners", t =>
            {
                t.HasCheckConstraint("ck_transport_owners_status", "verification_status IN ('PENDING', 'APPROVED', 'REJECTED')");
                t.HasCheckConstraint("ck_transport_owners_type",
                    "organization_type IN ('Individual Bus Owner', 'Transport Company', 'Bus Owners'' Association')");
            });
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => x.UserId).IsUnique();
            e.HasIndex(x => x.RegistrationNumber).IsUnique().HasFilter("registration_number IS NOT NULL");
            e.HasIndex(x => x.TradeLicenseNumber).IsUnique().HasFilter("trade_license_number IS NOT NULL");
            e.HasIndex(x => x.NidNumberHash).IsUnique();
            e.HasIndex(x => new { x.VerificationStatus, x.SubmittedAt });
            e.Ignore(x => x.ApplicationCode);
        });

        b.Entity<TransportOwnerDocument>(e =>
        {
            e.ToTable("transport_owner_documents", t => t.HasCheckConstraint("ck_transport_owner_documents_type",
                "document_type IN ('trade_license', 'registration_certificate', 'representative_id', 'organization_logo')"));
            e.HasOne(x => x.TransportOwner).WithMany(o => o.Documents).HasForeignKey(x => x.TransportOwnerId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.TransportOwnerId, x.DocumentType }).IsUnique();
        });

        b.Entity<TransportOwnerVerificationHistory>(e =>
        {
            e.ToTable("transport_owner_verification_history");
            e.HasOne(x => x.TransportOwner).WithMany(o => o.History).HasForeignKey(x => x.TransportOwnerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Admin).WithMany().HasForeignKey(x => x.AdminId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.TransportOwnerId, x.CreatedAt });
        });

        // Buses an approved owner registered. A registration number is unique among buses that are not deleted;
        // deleted rows are kept. Documents go with their bus, and buses with their organisation.
        b.Entity<OwnerBus>(e =>
        {
            e.ToTable("owner_buses", t =>
            {
                t.HasCheckConstraint("ck_owner_buses_capacity", "capacity BETWEEN 1 AND 150");
                t.HasCheckConstraint("ck_owner_buses_type", "bus_type IN ('AC', 'Non-AC')");
                t.HasCheckConstraint("ck_owner_buses_status", "status IN ('ACTIVE', 'INACTIVE')");
                t.HasCheckConstraint("ck_owner_buses_year", "manufacturing_year IS NULL OR manufacturing_year BETWEEN 1970 AND 2200");
            });
            e.HasOne(x => x.TransportOwner).WithMany().HasForeignKey(x => x.TransportOwnerId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => x.RegistrationKey).IsUnique().HasFilter("deleted_at IS NULL");
            e.HasIndex(x => new { x.TransportOwnerId, x.CreatedAt });
            // Live fleet tracking: a driver is linked (asked or accepted) to at most one bus that is not deleted.
            e.HasOne(x => x.AssignedDriver).WithMany().HasForeignKey(x => x.AssignedDriverId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.AssignedDriverId).IsUnique().HasFilter("deleted_at IS NULL AND assigned_driver_id IS NOT NULL");
        });

        b.Entity<OwnerBusDocument>(e =>
        {
            e.ToTable("owner_bus_documents", t => t.HasCheckConstraint("ck_owner_bus_documents_type",
                "document_type IN ('registration_certificate', 'fitness_certificate', 'route_permit', 'other')"));
            e.HasOne(x => x.OwnerBus).WithMany(o => o.Documents).HasForeignKey(x => x.OwnerBusId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.OwnerBusId, x.DocumentType }).IsUnique();
        });

        b.Entity<DriverDocument>(e =>
        {
            e.HasOne(x => x.DriverProfile).WithMany(p => p.Documents).HasForeignKey(x => x.DriverProfileId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.DriverProfileId, x.DocumentType }).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("ck_driver_documents_type",
                "document_type IN ('license_front', 'license_back', 'nid_front', 'nid_back', 'profile_photo')"));
        });

        b.Entity<DriverVerificationHistory>(e =>
        {
            e.HasOne(x => x.DriverProfile).WithMany(p => p.History).HasForeignKey(x => x.DriverProfileId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Admin).WithMany().HasForeignKey(x => x.AdminId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.DriverProfileId, x.CreatedAt });
        });

        b.Entity<DriverBusAssignment>(e =>
        {
            e.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.AssignedByAdmin).WithMany().HasForeignKey(x => x.AssignedByAdminId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.DriverId, x.IsActive });
            // A driver has at most one active assignment to the same bus.
            e.HasIndex(x => new { x.DriverId, x.BusId }).IsUnique().HasFilter("is_active").HasDatabaseName("ix_driver_bus_assignments_one_active");
        });

        // F22: duty schedules and trips. A driver has at most one trip in progress (partial unique index), and
        // arrival is always after departure.
        b.Entity<DriverBusAssignment>(e =>
            e.HasOne(x => x.IndividualBus).WithMany().HasForeignKey(x => x.IndividualBusId).OnDelete(DeleteBehavior.SetNull));

        b.Entity<DriverTrip>(e =>
        {
            e.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.IndividualBus).WithMany().HasForeignKey(x => x.IndividualBusId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Assignment).WithMany().HasForeignKey(x => x.AssignmentId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Version).IsRowVersion();
            e.Ignore(x => x.Code);
            e.HasIndex(x => new { x.DriverId, x.ScheduleDate });
            e.HasIndex(x => new { x.DriverId, x.Status, x.ScheduledDeparture });
            e.HasIndex(x => new { x.BusId, x.ScheduleDate });
            e.HasIndex(x => new { x.IndividualBusId, x.ScheduledDeparture });
            e.HasIndex(x => new { x.Status, x.ScheduledDeparture });
            e.HasIndex(x => x.DriverId).IsUnique().HasFilter("status = 'IN_PROGRESS'").HasDatabaseName("ix_driver_trips_one_in_progress");
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_driver_trips_status", "status IN ('SCHEDULED', 'IN_PROGRESS', 'COMPLETED', 'CANCELLED', 'MISSED')");
                t.HasCheckConstraint("ck_driver_trips_direction", "direction IN ('FORWARD', 'RETURN')");
                t.HasCheckConstraint("ck_driver_trips_times", "scheduled_arrival > scheduled_departure");
                t.HasCheckConstraint("ck_driver_trips_actual", "actual_arrival IS NULL OR (actual_departure IS NOT NULL AND actual_arrival >= actual_departure)");
                t.HasCheckConstraint("ck_driver_trips_duration", "duration_minutes IS NULL OR duration_minutes >= 0");
            });
        });

        b.Entity<DriverWorkingStatus>(e =>
        {
            e.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => x.CurrentStatus);
            e.ToTable(t => t.HasCheckConstraint("ck_driver_working_statuses_status",
                "current_status IN ('AVAILABLE', 'ON_DUTY', 'ON_TRIP', 'BREAK', 'OFF_DUTY', 'UNAVAILABLE')"));
        });

        // F23: one live-location row per trip, updated in place.
        b.Entity<LiveLocation>(e =>
        {
            e.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.IndividualBus).WithMany().HasForeignKey(x => x.IndividualBusId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.TripId).IsUnique();
            e.HasIndex(x => new { x.DriverId, x.IsSharing });
            e.HasIndex(x => new { x.BusId, x.IsSharing });
            e.HasIndex(x => x.IndividualBusId);
            e.HasIndex(x => new { x.IsSharing, x.LastUpdatedAt });
            e.HasOne(x => x.OwnerBus).WithMany().HasForeignKey(x => x.OwnerBusId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.OwnerBusId);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_live_locations_latitude", "latitude IS NULL OR latitude BETWEEN -90 AND 90");
                t.HasCheckConstraint("ck_live_locations_longitude", "longitude IS NULL OR longitude BETWEEN -180 AND 180");
                t.HasCheckConstraint("ck_live_locations_heading", "heading IS NULL OR heading BETWEEN 0 AND 360");
            });
        });

        // Live fleet tracking: the thinned path of a fleet bus during its trips, read by bus and time.
        b.Entity<BusLocationPoint>(e =>
        {
            e.HasOne(x => x.OwnerBus).WithMany().HasForeignKey(x => x.OwnerBusId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.OwnerBusId, x.RecordedAt });
            e.HasIndex(x => new { x.TripId, x.RecordedAt });
            e.HasIndex(x => x.RecordedAt);
        });

        // An owner's alerts. At most one alert of a type is going on (not ended) for a trip at a time.
        b.Entity<FleetAlert>(e =>
        {
            e.ToTable("fleet_alerts", t => t.HasCheckConstraint("ck_fleet_alerts_type", "type IN ('ROUTE_DEVIATION', 'GPS_OFFLINE', 'DELAYED')"));
            e.HasOne(x => x.TransportOwner).WithMany().HasForeignKey(x => x.TransportOwnerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.OwnerBus).WithMany().HasForeignKey(x => x.OwnerBusId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Trip).WithMany().HasForeignKey(x => x.TripId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.TransportOwnerId, x.StartedAt });
            e.HasIndex(x => new { x.OwnerBusId, x.StartedAt });
            e.HasIndex(x => new { x.TripId, x.Type }).IsUnique().HasFilter("ended_at IS NULL AND trip_id IS NOT NULL");
        });

        b.Entity<DriverStatusHistory>(e =>
        {
            e.HasOne(x => x.Driver).WithMany().HasForeignKey(x => x.DriverId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.DriverId, x.ChangedAt });
            e.ToTable(t => t.HasCheckConstraint("ck_driver_status_history_changed_by", "changed_by IN ('driver', 'system', 'admin')"));
        });

        // F19: a commuter's travel preferences. One user has many (UserId is indexed, never unique).
        b.Entity<TravelPreference>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => x.BusId);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_travel_preferences_weekly_frequency", "weekly_frequency BETWEEN 1 AND 7");
                t.HasCheckConstraint("ck_travel_preferences_travel_days", "cardinality(travel_days) BETWEEN 1 AND 7");
                t.HasCheckConstraint("ck_travel_preferences_bus_type", "bus_type IN ('AC', 'Non-AC', 'Both')");
                t.HasCheckConstraint("ck_travel_preferences_purpose",
                    "travel_purpose IN ('University', 'Office', 'Coaching', 'Shopping', 'Medical', 'Personal', 'Other')");
                t.HasCheckConstraint("ck_travel_preferences_text", @"preference_name ~ '\S' AND start_location ~ '\S' AND destination ~ '\S'");
            });
        });

        // F20: route and stop suggestions. Only an admin's approval changes buses / bus_stops.
        b.Entity<RouteSuggestion>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.ReviewedBy).WithMany().HasForeignKey(x => x.ReviewedById).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.RelatedBus).WithMany().HasForeignKey(x => x.RelatedBusId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.RelatedBusStop).WithMany().HasForeignKey(x => x.RelatedBusStopId).OnDelete(DeleteBehavior.SetNull);
            e.Property(x => x.Version).IsRowVersion();
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => new { x.Status, x.CreatedAt });
            e.HasIndex(x => x.RelatedBusId);
            e.HasIndex(x => x.RelatedBusStopId);
            e.HasIndex(x => x.ReviewedById);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_route_suggestions_type", "type IN ('NEW_ROUTE', 'NEW_STOP', 'INCORRECT_INFORMATION')");
                t.HasCheckConstraint("ck_route_suggestions_status", "status IN ('PENDING', 'APPROVED', 'REJECTED')");
                t.HasCheckConstraint("ck_route_suggestions_text", @"title ~ '\S' AND description ~ '\S'");
                t.HasCheckConstraint("ck_route_suggestions_coordinates",
                    "(latitude IS NULL) = (longitude IS NULL) AND (latitude IS NULL OR (latitude BETWEEN -90 AND 90 AND longitude BETWEEN -180 AND 180))");
                t.HasCheckConstraint("ck_route_suggestions_reviewed", "status = 'PENDING' OR reviewed_at IS NOT NULL");
            });
        });

        b.Entity<RouteSuggestionStop>(e =>
        {
            e.HasOne(x => x.Suggestion).WithMany(s => s.Stops).HasForeignKey(x => x.SuggestionId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.SuggestionId, x.Order }).IsUnique();
        });

        // F20: Missed Boarding Assistant. Deleting an account deletes its sessions and reports; deleting a route or a
        // stop deletes its sessions, reports and statistics.
        b.Entity<BoardingSession>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.BusStop).WithMany().HasForeignKey(x => x.BusStopId).OnDelete(DeleteBehavior.Cascade);
            e.Property(x => x.Version).IsRowVersion();
            // One open wait per commuter, enforced by the database even when two requests race.
            e.HasIndex(x => x.UserId).IsUnique().HasFilter("status = 'WAITING'")
                .HasDatabaseName("ix_boarding_sessions_one_waiting_per_user");
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            // The approach alert looks up waiting sessions by route; the expiry job by status and expiry time.
            e.HasIndex(x => new { x.BusId, x.Status });
            e.HasIndex(x => new { x.Status, x.ExpiresAt });
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_boarding_sessions_status", "status IN ('WAITING','BOARDED','COULD_NOT_BOARD','EXPIRED','CANCELLED')");
                t.HasCheckConstraint("ck_boarding_sessions_direction", "direction IN ('FORWARD','RETURN')");
                t.HasCheckConstraint("ck_boarding_sessions_expiry", "expires_at > started_at");
                t.HasCheckConstraint("ck_boarding_sessions_completed", "status = 'WAITING' OR completed_at IS NOT NULL");
            });
        });

        b.Entity<BoardingReport>(e =>
        {
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Session).WithOne(s => s.Report).HasForeignKey<BoardingReport>(x => x.SessionId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.BusStop).WithMany().HasForeignKey(x => x.BusStopId).OnDelete(DeleteBehavior.Cascade);
            // One report per session; demo rows have no session.
            e.HasIndex(x => x.SessionId).IsUnique().HasFilter("session_id IS NOT NULL")
                .HasDatabaseName("ix_boarding_reports_one_per_session");
            // Statistics read reports by bus and stop over a time window; insights by bus; anti-spam by user.
            e.HasIndex(x => new { x.BusId, x.BusStopId, x.ReportedAt });
            e.HasIndex(x => new { x.BusId, x.ReportedAt });
            e.HasIndex(x => new { x.BusStopId, x.ReportedAt });
            e.HasIndex(x => new { x.UserId, x.CreatedAt });
            e.HasIndex(x => x.ReportedAt);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("ck_boarding_reports_outcome",
                    "(outcome = 'BOARDED' AND reason IS NULL) OR (outcome = 'COULD_NOT_BOARD' AND reason IN ('CROWDED','DID_NOT_STOP','OTHER'))");
                t.HasCheckConstraint("ck_boarding_reports_crowd_level", "crowd_level IS NULL OR crowd_level IN ('LOW','MEDIUM','HIGH')");
                t.HasCheckConstraint("ck_boarding_reports_direction", "direction IN ('FORWARD','RETURN')");
                t.HasCheckConstraint("ck_boarding_reports_hour", "local_hour BETWEEN 0 AND 23");
                t.HasCheckConstraint("ck_boarding_reports_day_type", "day_type IN ('WORKDAY','FRIDAY','SATURDAY','HOLIDAY')");
                // A real report always belongs to a session; only demo rows may stand alone.
                t.HasCheckConstraint("ck_boarding_reports_session", "is_demo OR session_id IS NOT NULL");
            });
        });

        b.Entity<StopBoardingStats>(e =>
        {
            e.HasOne(x => x.Bus).WithMany().HasForeignKey(x => x.BusId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.BusStop).WithMany().HasForeignKey(x => x.BusStopId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.BusId, x.BusStopId, x.Hour, x.DayType }).IsUnique()
                .HasDatabaseName("ix_stop_boarding_stats_bucket");
            e.HasIndex(x => x.BusStopId);
            e.ToTable("stop_boarding_stats", t =>
            {
                t.HasCheckConstraint("ck_stop_boarding_stats_hour", "hour BETWEEN 0 AND 23");
                t.HasCheckConstraint("ck_stop_boarding_stats_day_type", "day_type IN ('WORKDAY','FRIDAY','SATURDAY','HOLIDAY')");
                t.HasCheckConstraint("ck_stop_boarding_stats_counts",
                    "total_reports >= 0 AND successful_boardings >= 0 AND failed_boardings >= 0 AND successful_boardings + failed_boardings = total_reports "
                    + "AND did_not_stop_reports BETWEEN 0 AND failed_boardings AND crowded_reports BETWEEN 0 AND failed_boardings");
                t.HasCheckConstraint("ck_stop_boarding_stats_weights",
                    "effective_sample_size >= 0 AND weighted_successes >= 0 AND weighted_successes <= effective_sample_size + 0.000001 "
                    + "AND weighted_success_rate BETWEEN 0 AND 1");
            });
        });
    }
}
