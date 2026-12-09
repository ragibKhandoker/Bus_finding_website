using Npgsql;
using System.Text;
using System.Text.Json.Serialization;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using SmartCommute.Server.Data;
using SmartCommute.Server.Extensions;
using SmartCommute.Server.Services;
using SmartCommute.Server.ViewModels;

var builder = WebApplication.CreateBuilder(args);

// Local, git-ignored overrides (Neon connection string, JWT secret). See appsettings.Local.example.json.
// Environment variables and command-line arguments are added again so they still win over the file.
builder.Configuration
    .AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: true)
    .AddEnvironmentVariables()
    .AddCommandLine(args);

// Hosts like Render tell the app which port to listen on through PORT.
if (Environment.GetEnvironmentVariable("PORT") is { Length: > 0 } port)
{
    builder.WebHost.UseUrls($"http://0.0.0.0:{port}");
}

// ---- Database (Neon PostgreSQL) ----
var connectionString = builder.Configuration.GetConnectionString("DefaultConnection");
if (string.IsNullOrWhiteSpace(connectionString))
{
    connectionString = Environment.GetEnvironmentVariable("DATABASE_URL");
}
if (string.IsNullOrWhiteSpace(connectionString))
{
    throw new InvalidOperationException(
        "No database connection string. Copy appsettings.Local.example.json to appsettings.Local.json and paste " +
        "your Neon connection string, or set the ConnectionStrings__DefaultConnection environment variable.");
}
builder.Services.AddDbContext<AppDbContext>(options => options
    .UseNpgsql(ConnectionStringHelper.ToNpgsql(connectionString), npgsql => npgsql.EnableRetryOnFailure(6, TimeSpan.FromSeconds(10), null))
    .UseSnakeCaseNamingConvention());

// ---- Authentication (JWT) ----
var jwt = builder.Configuration.GetSection("Jwt").Get<JwtOptions>() ?? new JwtOptions();
if (jwt.Secret.Length < 32)
{
    throw new InvalidOperationException("Jwt:Secret must be at least 32 characters. Set it in appsettings.Local.json or the Jwt__Secret environment variable.");
}
builder.Services.Configure<JwtOptions>(builder.Configuration.GetSection("Jwt"));
builder.Services.Configure<RewardOptions>(builder.Configuration.GetSection("Rewards"));
builder.Services.Configure<PromotionOptions>(builder.Configuration.GetSection("Promotions"));
builder.Services.Configure<LostFoundOptions>(builder.Configuration.GetSection("LostFound"));
builder.Services.Configure<ComplaintOptions>(builder.Configuration.GetSection("Complaints"));
builder.Services.Configure<RouteSuggestionOptions>(builder.Configuration.GetSection("RouteSuggestions"));
builder.Services.Configure<GeoOptions>(builder.Configuration.GetSection("Geo"));
builder.Services.Configure<GoogleSignInOptions>(builder.Configuration.GetSection("GoogleSignIn"));
builder.Services.Configure<EmailOptions>(builder.Configuration.GetSection("Email"));
builder.Services.AddSingleton<IGoogleTokenVerifier, GoogleTokenVerifier>();
builder.Services.Configure<RideShareOptions>(builder.Configuration.GetSection("RideShare"));
builder.Services.Configure<VerificationOptions>(builder.Configuration.GetSection("Verification"));
builder.Services.Configure<BusPhotoOptions>(builder.Configuration.GetSection("BusPhotos"));
builder.Services.Configure<GoogleMapsOptions>(builder.Configuration.GetSection("GoogleMaps"));
builder.Services.Configure<DriverVerificationOptions>(builder.Configuration.GetSection("DriverVerification"));
builder.Services.Configure<DriverTripOptions>(builder.Configuration.GetSection("DriverTrips"));
builder.Services.Configure<LiveLocationOptions>(builder.Configuration.GetSection("LiveLocation"));
builder.Services.Configure<FleetTrackingOptions>(builder.Configuration.GetSection("FleetTracking"));
builder.Services.Configure<BookingOptions>(builder.Configuration.GetSection("Bookings"));
builder.Services.Configure<BoardingOptions>(builder.Configuration.GetSection("Boarding"));

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt.Issuer,
            ValidateAudience = true,
            ValidAudience = jwt.Audience,
            ValidateIssuerSigningKey = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Secret)),
            ValidateLifetime = true,
            ClockSkew = TimeSpan.FromMinutes(1),
            NameClaimType = "name",
            RoleClaimType = "role",
        };
        // Keep 401/403 bodies in the same JSON shape as every other error.
        options.Events = new JwtBearerEvents
        {
            // Live fleet tracking: a browser cannot send headers when it opens a WebSocket, so the SignalR client sends
            // the token in the query string. It is read there only for the hub, never for the REST API.
            OnMessageReceived = context =>
            {
                var token = context.Request.Query["access_token"];
                if (!string.IsNullOrEmpty(token) && context.HttpContext.Request.Path.StartsWithSegments(SmartCommute.Server.Hubs.FleetHub.Path))
                {
                    context.Token = token;
                }
                return Task.CompletedTask;
            },
            // A valid signature is not enough: the token's session must still exist and not be signed out.
            OnTokenValidated = async context =>
            {
                if (!Guid.TryParse(context.Principal?.FindFirst("jti")?.Value, out var sessionId))
                {
                    context.Fail("Token has no session.");
                    return;
                }
                var db = context.HttpContext.RequestServices.GetRequiredService<AppDbContext>();
                var now = DateTime.UtcNow;
                // Also read whether the user still has to replace a temporary password (see the check below).
                var mustChangePassword = await db.UserSessions
                    .Where(s => s.Id == sessionId && s.RevokedAt == null && s.ExpiresAt > now)
                    .Select(s => (bool?)s.User!.MustChangePassword)
                    .FirstOrDefaultAsync();
                if (mustChangePassword is null)
                {
                    context.Fail("Session has ended.");
                }
                else if (mustChangePassword == true)
                {
                    context.HttpContext.Items[MustChangePasswordGate.ItemKey] = true;
                }
            },
            OnChallenge = async context =>
            {
                context.HandleResponse();
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                var message = context.AuthenticateFailure is null
                    ? "Please sign in to continue."
                    : "Your session has expired. Please sign in again.";
                await context.Response.WriteAsJsonAsync(new ErrorResponse(message));
            },
            OnForbidden = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return context.Response.WriteAsJsonAsync(new ErrorResponse("You are not allowed to do that."));
            },
        };
    });
// F21: whether a driver is verified (and assigned to a bus) is read from the database, never from the token.
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(DriverPolicies.Approved, policy => policy.RequireAuthenticatedUser().AddRequirements(new DriverAccessRequirement(false)));
    options.AddPolicy(DriverPolicies.Assigned, policy => policy.RequireAuthenticatedUser().AddRequirements(new DriverAccessRequirement(true)));
});
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, DriverAccessHandler>();
// Bus owners: whether the organisation is approved is likewise read from the database.
builder.Services.AddAuthorizationBuilder()
    .AddPolicy(BusOwnerPolicies.Approved, policy => policy.RequireAuthenticatedUser().AddRequirements(new BusOwnerAccessRequirement()));
builder.Services.AddScoped<Microsoft.AspNetCore.Authorization.IAuthorizationHandler, BusOwnerAccessHandler>();

// ---- Rate limiting for endpoints that are easy to abuse (password/PIN guessing, SOS spam) ----
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.OnRejected = (context, ct) =>
        new ValueTask(context.HttpContext.Response.WriteAsJsonAsync(new ErrorResponse("Too many attempts. Please wait a minute and try again."), ct));
    // Counted per client IP and per endpoint, so signing up does not use up the login allowance.
    options.AddPolicy("strict", context => RateLimitPartition.GetFixedWindowLimiter(
        $"{context.Connection.RemoteIpAddress}|{context.Request.Path}",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 10, Window = TimeSpan.FromMinutes(1) }));
    // Google Maps requests are billed, so each caller gets a modest number per minute.
    options.AddPolicy("maps", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst("id")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
    // Chat messages: generous for a conversation, but stops a script flooding someone's inbox.
    options.AddPolicy("chat-send", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst("id")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 60, Window = TimeSpan.FromMinutes(1) }));
    // Friend codes are short, so searches are limited per user to stop anyone walking through every code.
    options.AddPolicy("friend-search", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst("id")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 30, Window = TimeSpan.FromMinutes(1) }));
    // Coupon checks and redemptions: enough to try a few codes, not enough to guess codes by brute force.
    // Crowd reports: a commuter may report several buses in a row, but not flood the list.
    options.AddPolicy("crowd-report", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst("id")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 12, Window = TimeSpan.FromMinutes(1) }));
    // F21: public driver registration, per client address. Each application carries several document images.
    var driverOptions = builder.Configuration.GetSection("DriverVerification").Get<DriverVerificationOptions>() ?? new DriverVerificationOptions();
    options.AddPolicy("driver-register", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = Math.Max(1, driverOptions.RegistrationsPerWindow), Window = TimeSpan.FromMinutes(10) }));
    // Public bus owner registration, per client address, with the same allowance as driver registration.
    options.AddPolicy("owner-register", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = Math.Max(1, driverOptions.RegistrationsPerWindow), Window = TimeSpan.FromMinutes(10) }));
    // F23: a driver's GPS updates. A phone sends one every few seconds; this leaves room for retries, no more.
    options.AddPolicy("live-location", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst("id")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 40, Window = TimeSpan.FromMinutes(1) }));
    // F20: starting a wait, cancelling it and reporting the outcome. A real commuter does a handful of these an hour.
    options.AddPolicy("boarding", context => RateLimitPartition.GetFixedWindowLimiter(
        context.User.FindFirst("id")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "anonymous",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 15, Window = TimeSpan.FromMinutes(1) }));
    options.AddPolicy("coupon", context => RateLimitPartition.GetFixedWindowLimiter(
        $"{context.User.FindFirst("id")?.Value ?? context.Connection.RemoteIpAddress?.ToString() ?? "anonymous"}|{context.Request.Path}",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(1) }));
});

// ---- CORS for the web client ----
var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
var isDevelopment = builder.Environment.IsDevelopment();
builder.Services.AddCors(options => options.AddDefaultPolicy(policy => policy
    .SetIsOriginAllowed(origin =>
    {
        if (allowedOrigins.Contains(origin.TrimEnd('/'), StringComparer.OrdinalIgnoreCase))
        {
            return true;
        }
        // In development accept the web client on any local port: Vite moves to 5174, 5175...
        // when 5173 is busy, and the page may be opened as localhost or 127.0.0.1.
        return isDevelopment && Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.IsLoopback;
    })
    .AllowAnyHeader()
    .AllowAnyMethod()));

// ---- MVC ----
builder.Services
    .AddControllersWithViews()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.NumberHandling = JsonNumberHandling.AllowReadingFromString;
        options.JsonSerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.Never;
    })
    .ConfigureApiBehaviorOptions(options =>
    {
        // Return the first validation message in the shared { success, message, error } shape.
        options.InvalidModelStateResponseFactory = context =>
        {
            var message = context.ModelState.Values
                .SelectMany(v => v.Errors)
                .Select(e => string.IsNullOrWhiteSpace(e.ErrorMessage) ? "Invalid request." : e.ErrorMessage)
                .FirstOrDefault() ?? "Invalid request.";
            return new BadRequestObjectResult(new ErrorResponse(message));
        };
    });

builder.Services.AddHttpClient<GeoService>((services, client) =>
{
    var geo = builder.Configuration.GetSection("Geo").Get<GeoOptions>() ?? new GeoOptions();
    client.Timeout = TimeSpan.FromSeconds(10);
    client.DefaultRequestHeaders.UserAgent.ParseAdd(geo.UserAgent);
});
builder.Services.AddScoped<JwtTokenService>();
builder.Services.AddScoped<FriendCodeGenerator>();
builder.Services.AddScoped<FriendService>();
builder.Services.AddScoped<ChatService>();
builder.Services.AddScoped<RideShareService>();
builder.Services.AddScoped<RideRequestService>();
builder.Services.AddScoped<RideCommunityService>();
builder.Services.AddScoped<RideLifecycle>();
builder.Services.AddScoped<ReviewService>();
builder.Services.AddScoped<OfferService>();
builder.Services.AddScoped<RewardConfigService>();
builder.Services.AddScoped<CashbackService>();
builder.Services.AddScoped<CouponService>();
builder.Services.AddScoped<RewardEngine>();
builder.Services.AddScoped<ReferralService>();
builder.Services.AddScoped<MembershipService>();
builder.Services.AddScoped<CampaignService>();
builder.Services.AddScoped<RewardInsightsService>();
builder.Services.AddScoped<PromotionAdminService>();
builder.Services.AddScoped<PromotionLifecycle>();
builder.Services.AddScoped<LostFoundService>();
builder.Services.AddScoped<LostFoundChatService>();
builder.Services.AddScoped<ComplaintService>();
builder.Services.AddScoped<CommuterProfileService>();
builder.Services.AddScoped<RouteSuggestionService>();
builder.Services.AddScoped<BusCrowdReportService>();
builder.Services.AddScoped<GpayService>();
builder.Services.AddScoped<WalletService>();
builder.Services.AddScoped<TripService>();
builder.Services.AddScoped<BusBookingService>();
builder.Services.AddScoped<DemandCalculationService>();
builder.Services.AddScoped<DemandPredictionService>();
builder.Services.AddScoped<FareService>();
builder.Services.AddScoped<NotificationService>();
builder.Services.AddScoped<ImageStorageService>();
builder.Services.AddScoped<BusPhotoService>();
builder.Services.AddScoped<PasswordResetService>();
builder.Services.AddScoped<EmailCodeResetService>();
// Password reset codes go out through the Gmail API (HTTPS); one sender keeps its access token between messages.
builder.Services.AddHttpClient(nameof(GmailEmailSender), client => client.Timeout = TimeSpan.FromSeconds(15));
builder.Services.AddSingleton<IEmailSender, GmailEmailSender>();
builder.Services.AddScoped<AccountService>();
builder.Services.AddScoped<AdminService>();
builder.Services.AddScoped<StatusService>();
builder.Services.AddScoped<BusService>();
builder.Services.AddScoped<FavoriteBusService>();
// Smart Favourite Bus module (Dhaka City buses only).
builder.Services.AddScoped<DhakaBusGuard>();
builder.Services.AddScoped<FavouriteMonitor>();
builder.Services.AddScoped<FavoriteCollectionService>();
builder.Services.AddScoped<FavouriteInsightsService>();
builder.Services.AddScoped<BusAlertService>();
builder.Services.AddHostedService<FavouriteMonitorHostedService>();
builder.Services.AddHostedService<RideLifecycleHostedService>();
builder.Services.AddHostedService<PromotionLifecycleHostedService>();
builder.Services.AddScoped<StopService>();
builder.Services.AddScoped<VerificationService>();
builder.Services.AddScoped<SupportService>();
// F21: driver registration and verification.
builder.Services.AddSingleton<SensitiveDataProtector>();
builder.Services.AddSingleton<IPrivateDocumentStore, LocalPrivateDocumentStore>();
builder.Services.AddScoped<FinanceService>();
builder.Services.AddScoped<DriverRegistrationService>();
builder.Services.AddScoped<DriverVerificationService>();
// Bus owner / transport owner registration and its admin verification.
builder.Services.AddScoped<BusOwnerService>();
// A verified bus owner's own buses.
builder.Services.AddScoped<OwnerBusService>();
// F22: driver duty schedules, trips and working status.
builder.Services.AddScoped<DriverTripService>();
builder.Services.AddScoped<DriverScheduleService>();
builder.Services.AddHostedService<DriverTripLifecycleHostedService>();
// F23: live bus locations.
builder.Services.AddScoped<LiveLocationService>();
// Live fleet tracking (bus owner): status, path, route deviation alerts, and real-time pushes over SignalR.
builder.Services.AddSignalR();
builder.Services.AddSingleton<SmartCommute.Server.Hubs.FleetNotifier>();
builder.Services.AddScoped<FleetTrackingService>();
builder.Services.AddHostedService<FleetMonitorHostedService>();
// F20: Missed Boarding Assistant.
builder.Services.AddScoped<BoardingService>();
builder.Services.AddScoped<BoardingInsightsService>();
builder.Services.AddHostedService<BoardingStatsHostedService>();
// API description (OpenAPI), served only in development at /openapi/v1.json.
builder.Services.AddOpenApi();
builder.Services.AddSingleton<BusRouteCache>();
builder.Services.AddMemoryCache();
builder.Services.AddHttpClient<GoogleRoutesService>(client => client.Timeout = TimeSpan.FromSeconds(10));

// The route list is a few hundred KB of JSON; compressed it is a small fraction of that.
builder.Services.AddResponseCompression(options =>
{
    options.EnableForHttps = true;
    options.Providers.Add<BrotliCompressionProvider>();
    options.Providers.Add<GzipCompressionProvider>();
});
builder.Services.Configure<BrotliCompressionProviderOptions>(options => options.Level = System.IO.Compression.CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(options => options.Level = System.IO.Compression.CompressionLevel.Fastest);

builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    options.KnownIPNetworks.Clear();
    options.KnownProxies.Clear();
});

var app = builder.Build();

app.UseForwardedHeaders();
app.UseResponseCompression();
app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
{
    var error = context.Features.Get<IExceptionHandlerFeature>()?.Error;
    var (status, message) = error switch
    {
        DbUpdateConcurrencyException => (StatusCodes.Status409Conflict, "That changed while you were updating it. Please try again."),
        BadHttpRequestException bad => (bad.StatusCode, "Invalid request."),
        _ => (StatusCodes.Status500InternalServerError, "Something went wrong on the server."),
    };
    if (status >= 500)
    {
        app.Logger.LogError(error, "Unhandled exception for {Method} {Path}", context.Request.Method, context.Request.Path);
        // In development the full error is also kept in App_Data/logs/server-errors.log (git-ignored), so it can be
        // read later instead of being copied out of the console.
        if (app.Environment.IsDevelopment())
        {
            try
            {
                var folder = Path.Combine(app.Environment.ContentRootPath, "App_Data", "logs");
                Directory.CreateDirectory(folder);
                await File.AppendAllTextAsync(Path.Combine(folder, "server-errors.log"),
                    $"==== {DateTime.UtcNow:O} {context.Request.Method} {context.Request.Path}{context.Request.QueryString} user={context.User.Identity?.Name ?? "-"}{Environment.NewLine}{error}{Environment.NewLine}{Environment.NewLine}");
            }
            catch (IOException)
            {
                // Logging must never break the error response.
            }
        }
    }
    context.Response.StatusCode = status;
    await context.Response.WriteAsJsonAsync(new ErrorResponse(message));
}));

// Verification images (NID, student pass) are private: they are no longer served from /uploads, only through
// GET /verify/... to their owner and admins (see ImageStorageService).
app.UseCors();
app.UseAuthentication();
app.UseAuthorization();
app.UseMiddleware<MustChangePasswordGate>();
app.UseRateLimiter();

app.MapControllers();
app.MapHub<SmartCommute.Server.Hubs.FleetHub>(SmartCommute.Server.Hubs.FleetHub.Path);
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

// Check the Neon connection, then apply pending migrations and seed starter data.
// If the database is unreachable the server still starts, so the status page at "/" can report it.
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    // Each step reports its own failure, so a migration or seeding problem is not mistaken for a bad connection.
    // Nothing here drops or resets data: migrations only add, and the seeder only inserts missing routes.
    var step = "connect";
    try
    {
        var serverTime = await db.Database.SqlQueryRaw<DateTime>("SELECT NOW() AS \"Value\"").SingleAsync();
        Console.WriteLine($"✅ Neon PostgreSQL Database Connected! (server time {serverTime:yyyy-MM-dd HH:mm:ss} UTC)");

        step = "migrate";
        var pending = (await db.Database.GetPendingMigrationsAsync()).ToList();
        await db.Database.MigrateAsync();
        Console.WriteLine(pending.Count == 0
            ? "✅ Database tables are up to date."
            : $"✅ Applied {pending.Count} migration(s): {string.Join(", ", pending)}");

        // Uploaded files live in the database too (FileVault), so a host that wipes its disk loses none and the local
        // and live backends show the same pictures. Files only on this machine's disk are copied up in the background.
        step = "files";
        FileVault.Use(new NpgsqlDataSourceBuilder(ConnectionStringHelper.ToNpgsql(connectionString)).Build());
        var fileFolders = new[] { Path.Combine(app.Environment.ContentRootPath, "App_Data"), Path.Combine(app.Environment.ContentRootPath, "wwwroot", "uploads") }
            .Where(Directory.Exists)
            .SelectMany(root => Directory.EnumerateDirectories(root, "*", SearchOption.AllDirectories).Prepend(root))
            .ToList();
        _ = Task.Run(async () =>
        {
            try
            {
                var copied = await FileVault.CopyDiskToDatabaseAsync(fileFolders);
                if (copied > 0) Console.WriteLine($"✅ Copied {copied} uploaded file(s) into the database.");
            }
            catch (Exception e)
            {
                app.Logger.LogWarning(e, "Could not copy uploaded files into the database");
            }
        });

        step = "seed";
        await DbSeeder.SeedAsync(scope.ServiceProvider, app.Configuration, app.Logger);
        // F15: the reward settings and membership tiers (from appsettings "Promotions" the first time), and in
        // Development example coupons and a campaign. Both only add what is missing.
        var rewardConfig = scope.ServiceProvider.GetRequiredService<RewardConfigService>();
        await rewardConfig.EnsureDefaultsAsync();
        if (app.Environment.IsDevelopment() && rewardConfig.Defaults.SeedDemoOffers)
        {
            await rewardConfig.SeedDemoOffersAsync();
        }
        // F20: synthetic Dhaka boarding reports, only in Development and only when Boarding:SeedDemoData is on. They
        // are flagged as demo and only counted where Boarding:IncludeDemoData is on (in memory, never in the shared table).
        var boardingOptions = app.Configuration.GetSection("Boarding").Get<BoardingOptions>() ?? new BoardingOptions();
        if (app.Environment.IsDevelopment() && boardingOptions.SeedDemoData)
        {
            var demo = await BoardingDemoSeeder.SeedAsync(db, scope.ServiceProvider.GetRequiredService<FriendCodeGenerator>(), boardingOptions, DateTime.UtcNow);
            Console.WriteLine($"✅ Boarding demo data: {demo.Reports} reports on {string.Join(", ", demo.Routes)}");
        }
        // Every user has a wallet: sign-up creates one, and this fills in any account made before that.
        var walletsCreated = await scope.ServiceProvider.GetRequiredService<WalletService>().CreateMissingWalletsAsync();
        if (walletsCreated > 0)
        {
            Console.WriteLine($"✅ Created {walletsCreated} missing wallet(s).");
        }
        // Load the routes into memory now, so the first visitor does not wait for the database.
        step = "cache";
        var routes = await app.Services.GetRequiredService<BusRouteCache>().AllAsync();
        Console.WriteLine($"✅ {routes.Count} bus routes in the database (loaded into memory).");
    }
    catch (Exception ex)
    {
        var reason = ex.GetBaseException().Message;
        switch (step)
        {
            case "connect":
                Console.WriteLine($"❌ Neon PostgreSQL Database Connection Failed: {reason}");
                Console.WriteLine("   Check ConnectionStrings:DefaultConnection in appsettings.Local.json.");
                break;
            case "migrate":
                Console.WriteLine($"❌ Database migration failed: {reason}");
                Console.WriteLine("   The database was left as it was. Fix the error above and restart the server.");
                break;
            case "cache":
                Console.WriteLine($"❌ Loading bus routes into memory failed: {reason}. They will load on the first request.");
                break;
            default:
                Console.WriteLine($"❌ Seeding starter data failed: {reason}");
                break;
        }
    }
}

try
{
    await app.RunAsync();
}
catch (IOException ex) when (ex.InnerException is Microsoft.AspNetCore.Connections.AddressInUseException)
{
    // Usually another copy of the server is still running. Explain that instead of printing a stack trace.
    Console.WriteLine($"❌ Could not start: {ex.Message}");
    Console.WriteLine("   Another program (often an earlier 'dotnet run') is already using this port.");
    Console.WriteLine("   Stop it with Ctrl+C in its terminal, or find it with: netstat -ano | findstr :3000");
    Environment.ExitCode = 1;
}

// Lets the integration tests (tests/SmartCommute.Tests) start the app with WebApplicationFactory<Program>.
public partial class Program;
