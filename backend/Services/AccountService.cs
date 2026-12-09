using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using SmartCommute.Server.Data;
using SmartCommute.Server.Models;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Server.Services;

// Who is signing in, recorded on the session.
public record ClientInfo(string? IpAddress, string UserAgent);

// A signed-in session: the user and the token their client sends from now on.
public record SignedIn(User User, string Token, DateTime ExpiresAt);

// A Google sign-in: the session, and whether it made a new account.
public record GoogleSignedIn(SignedIn SignedIn, bool Created);

// Accounts: sign-up, sign-in and sessions, profile and password changes. AuthController calls this.
public class AccountService(
    AppDbContext db,
    JwtTokenService tokens,
    FriendCodeGenerator friendCodes,
    OfferService offers,
    NotificationService notifications,
    PasswordResetService passwordResets,
    ReferralService? referrals = null,
    CouponService? coupons = null)
{

    public async Task<ServiceResult<SignedIn>> SignupAsync(SignupRequest request, ClientInfo client)
    {
        var name = request.Name.Trim();
        if (name.Length < 2)
        {
            return ServiceResult<SignedIn>.BadRequest("Name must be between 2 and 100 characters.");
        }
        if (PasswordHashing.IsTooLong(request.Password))
        {
            return ServiceResult<SignedIn>.BadRequest("Password is too long. Use at most 72 characters.");
        }
        if (request.Password.Trim().Length == 0)
        {
            return ServiceResult<SignedIn>.BadRequest("Password cannot be only spaces.");
        }

        var role = string.IsNullOrWhiteSpace(request.Role) ? UserRoles.Commuter : request.Role.Trim().ToLowerInvariant();
        if (!UserRoles.SelfAssignable.Contains(role))
        {
            return ServiceResult<SignedIn>.BadRequest("Role must be commuter, driver or bus_owner.");
        }
        if (UserGenders.Normalize(request.Gender) is not { } gender)
        {
            return ServiceResult<SignedIn>.BadRequest($"Gender must be one of: {string.Join(", ", UserGenders.All)}.");
        }

        var email = request.Email.Trim().ToLowerInvariant();
        if (await db.Users.AnyAsync(u => u.Email == email))
        {
            return ServiceResult<SignedIn>.Conflict("An account with this email already exists.");
        }
        // A friend's referral code is checked before the account is made, so a mistyped code can be fixed.
        Guid? referrerId = null;
        if (referrals is not null)
        {
            var (referrer, problem) = await referrals.ForSignupAsync(request.ReferralCode);
            if (problem is not null)
            {
                return ServiceResult<SignedIn>.BadRequest(problem);
            }
            referrerId = referrer;
        }

        var created = await CreateAccountAsync(name, email, gender, role, request.Password, referrerId, request.ReferralCode);
        if (created is null)
        {
            // Another sign-up with the same email won the race between the check above and the insert.
            return ServiceResult<SignedIn>.Conflict("An account with this email already exists.");
        }

        // Sign the new user straight in so the client does not need a second login call.
        return ServiceResult<SignedIn>.Ok(await StartSessionAsync(created, client), "Account created successfully.");
    }

    // Saves a new account with its wallet, welcome offers, coupons and referral, all in one transaction. Null when an
    // account with this email was saved first by a simultaneous sign-up.
    private async Task<User?> CreateAccountAsync(string name, string email, string gender, string role, string password,
        Guid? referrerId = null, string? referralCode = null)
    {
        var user = new User
        {
            Name = name,
            Email = email,
            Gender = gender,
            Role = role,
            FriendCode = await friendCodes.GenerateUniqueAsync(),
        };
        user.PasswordHash = PasswordHashing.Hash(password);
        db.Users.Add(user);
        var wallet = new Wallet { User = user };
        db.Wallets.Add(wallet);
        // The welcome offer from the Rewards settings is saved in the same transaction as the account.
        offers.AddWelcomeOffers(user, wallet);
        // F15: the welcome coupons and the referral, saved with the account (so they exist exactly when it does).
        if (coupons is not null)
        {
            await coupons.IssueWelcomeAsync(user, DateTime.UtcNow);
        }
        if (referrals is not null && referrerId is { } inviter)
        {
            referrals.AddForNewUser(user, inviter, referralCode!);
        }
        // The user, wallet, offers and friend code are saved together. If a simultaneous sign-up took the same friend
        // code first, the unique index rejects the insert and it is retried with a new code.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await db.SaveChangesAsync();
                break;
            }
            catch (DbUpdateException ex) when (IsEmailClash(ex))
            {
                db.ChangeTracker.Clear();
                return null;
            }
            catch (DbUpdateException ex) when (FriendCodeGenerator.IsCodeClash(ex) && attempt < 5)
            {
                user.FriendCode = await friendCodes.GenerateUniqueAsync();
            }
        }
        return user;
    }

    // "Continue with Google": google is the person Google vouched for (the ID token was already checked against our
    // client ID). An account with that email signs in; without one, a new account is made with role (commuter,
    // driver or bus_owner; commuter when not given), just like the basic sign-up form. Created tells the two apart.
    // role, when given, must match an existing account's role, as on the password sign-in. Admin accounts never sign
    // in this way.
    public async Task<ServiceResult<GoogleSignedIn>> GoogleSignInAsync(GoogleIdentity google, string? role, ClientInfo client)
    {
        var email = google.Email.Trim().ToLowerInvariant();
        if (!google.EmailVerified || email.Length == 0)
        {
            return ServiceResult<GoogleSignedIn>.BadRequest("Your Google account's email address is not verified, so it cannot be used to sign in.");
        }
        var wanted = string.IsNullOrWhiteSpace(role) ? null : role.Trim().ToLowerInvariant();

        var existing = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
        if (existing is not null)
        {
            if (existing.Role == UserRoles.Admin)
            {
                return ServiceResult<GoogleSignedIn>.Forbidden("Admin accounts sign in with their password.");
            }
            if (wanted is not null && wanted != existing.Role)
            {
                return ServiceResult<GoogleSignedIn>.Forbidden(WrongRoleMessage(existing.Role));
            }
            return ServiceResult<GoogleSignedIn>.Ok(new GoogleSignedIn(await StartSessionAsync(existing, client), false));
        }

        var newRole = wanted ?? UserRoles.Commuter;
        if (!UserRoles.SelfAssignable.Contains(newRole))
        {
            return ServiceResult<GoogleSignedIn>.BadRequest("Role must be commuter, driver or bus_owner.");
        }
        var name = (google.Name ?? "").Trim();
        if (name.Length < 2)
        {
            name = email.Split('@')[0];
        }
        if (name.Length > 100)
        {
            name = name[..100];
        }
        // The account has no password of its own: a long random one nobody knows. The person can still set one later
        // with Forgot password.
        var password = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(24)) + "a1";
        var created = await CreateAccountAsync(name, email, UserGenders.Unspecified, newRole, password);
        if (created is null)
        {
            // Made a moment ago by another request (a double click): sign in to that one.
            var raced = await db.Users.FirstAsync(u => u.Email == email);
            return ServiceResult<GoogleSignedIn>.Ok(new GoogleSignedIn(await StartSessionAsync(raced, client), false));
        }
        return ServiceResult<GoogleSignedIn>.Ok(new GoogleSignedIn(await StartSessionAsync(created, client), true), "Account created successfully.");
    }

    // role: the role chosen on the sign-in form. The account must have exactly that role, or no session is made.
    public async Task<ServiceResult<SignedIn>> LoginAsync(string email, string password, ClientInfo client, string? role = null)
    {
        email = email.Trim().ToLowerInvariant();
        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == email);
        if (user is null)
        {
            return ServiceResult<SignedIn>.Unauthorized("Invalid email or password.");
        }

        var result = PasswordHashing.Verify(user, password);
        if (result == PasswordCheck.Failed)
        {
            return ServiceResult<SignedIn>.Unauthorized("Invalid email or password.");
        }
        // Each account signs in only through the role it was registered with. Checked after the password, so the
        // role of an account is only told to someone who knows its password.
        if (!string.IsNullOrWhiteSpace(role) && !string.Equals(role.Trim(), user.Role, StringComparison.OrdinalIgnoreCase))
        {
            return ServiceResult<SignedIn>.Forbidden(WrongRoleMessage(user.Role));
        }
        // A temporary password from an admin only works for a limited time.
        if (user.MustChangePassword && user.TemporaryPasswordExpiresAt is { } expires && expires <= DateTime.UtcNow)
        {
            return ServiceResult<SignedIn>.Unauthorized(
                "This temporary password has expired. Choose Forgot password? to ask the admin for a new one.");
        }
        // An account from before bcrypt: store a bcrypt hash now that the password is known.
        if (result == PasswordCheck.OkNeedsRehash)
        {
            user.PasswordHash = PasswordHashing.Hash(password);
        }
        return ServiceResult<SignedIn>.Ok(await StartSessionAsync(user, client));
    }

    // Ends one session; its token is rejected from then on.
    public Task<int> LogoutAsync(Guid sessionId) => db.UserSessions
        .Where(s => s.Id == sessionId && s.RevokedAt == null)
        .ExecuteUpdateAsync(s => s.SetProperty(x => x.RevokedAt, DateTime.UtcNow));

    // The signed-in user and when their session ends, or null if the account is gone.
    public async Task<(User User, DateTime? ExpiresAt)?> ValidateAsync(Guid userId, Guid? sessionId)
    {
        var user = await db.Users.FindAsync(userId);
        if (user is null)
        {
            return null;
        }
        var expiresAt = await db.UserSessions
            .Where(s => s.Id == sessionId)
            .Select(s => (DateTime?)s.ExpiresAt)
            .FirstOrDefaultAsync();
        return (user, expiresAt);
    }

    public async Task<string?> FriendCodeAsync(Guid userId) => (await db.Users.FindAsync(userId))?.FriendCode;

    public async Task<ServiceResult<User>> UpdateProfileAsync(Guid userId, UpdateProfileRequest request)
    {
        var user = await db.Users.FindAsync(userId);
        if (user is null)
        {
            return ServiceResult<User>.NotFound("User not found.");
        }

        if (!string.IsNullOrWhiteSpace(request.Email))
        {
            var email = request.Email.Trim().ToLowerInvariant();
            if (email != user.Email && await db.Users.AnyAsync(u => u.Email == email))
            {
                return ServiceResult<User>.Conflict("That email is already used by another account.");
            }
            user.Email = email;
        }
        if (request.Name is not null)
        {
            var name = request.Name.Trim();
            if (name.Length < 2)
            {
                return ServiceResult<User>.BadRequest("Name must be between 2 and 100 characters.");
            }
            user.Name = name;
        }
        if (!string.IsNullOrWhiteSpace(request.Gender))
        {
            if (UserGenders.Normalize(request.Gender) is not { } gender)
            {
                return ServiceResult<User>.BadRequest($"Gender must be one of: {string.Join(", ", UserGenders.All)}.");
            }
            user.Gender = gender;
        }
        if (request.Phone is not null)
        {
            user.Phone = OptionalText(request.Phone);
        }
        if (request.WhatsApp is not null)
        {
            if (WhatsAppNumber.Normalize(request.WhatsApp) is not { } whatsApp)
            {
                return ServiceResult<User>.BadRequest("Enter a valid WhatsApp number, like 01712-345678 or +8801712345678.");
            }
            user.WhatsApp = whatsApp.Length == 0 ? null : whatsApp;
        }
        if (request.Bio is not null)
        {
            user.Bio = OptionalText(request.Bio);
        }
        if (request.HomeArea is not null)
        {
            user.HomeArea = OptionalText(request.HomeArea);
        }
        if (request.WorkArea is not null)
        {
            user.WorkArea = OptionalText(request.WorkArea);
        }
        user.UpdatedAt = DateTime.UtcNow;
        notifications.Notify(user.Id, "Profile updated", "Your profile has been updated.", NotificationTypes.Success,
            category: NotificationCategories.Account);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (IsEmailClash(ex))
        {
            // Another account took the same email between the check above and the update.
            return ServiceResult<User>.Conflict("That email is already used by another account.");
        }
        return ServiceResult<User>.Ok(user, "Your profile has been updated.");
    }

    public async Task<ServiceResult<User>> UpdatePasswordAsync(Guid userId, string currentPassword, string newPassword)
    {
        var user = await db.Users.FindAsync(userId);
        if (user is null)
        {
            return ServiceResult<User>.NotFound("User not found.");
        }
        if (PasswordHashing.Verify(user, currentPassword) == PasswordCheck.Failed)
        {
            return ServiceResult<User>.BadRequest("Current password is incorrect.");
        }
        if (PasswordHashing.IsTooLong(newPassword))
        {
            return ServiceResult<User>.BadRequest("Password is too long. Use at most 72 characters.");
        }

        var replacingTemporary = user.MustChangePassword;
        if (replacingTemporary)
        {
            // The new password must be a real one, not the temporary password again.
            if (newPassword == currentPassword)
            {
                return ServiceResult<User>.BadRequest("Choose a new password that is different from the temporary one.");
            }
            if (!newPassword.Any(char.IsLetter) || !newPassword.Any(char.IsDigit))
            {
                return ServiceResult<User>.BadRequest("Password must contain at least one letter and one number.");
            }
        }

        user.PasswordHash = PasswordHashing.Hash(newPassword);
        user.MustChangePassword = false;
        user.TemporaryPasswordExpiresAt = null;
        user.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        if (replacingTemporary)
        {
            await passwordResets.CompleteAsync(user.Id);
        }
        return ServiceResult<User>.Ok(user, "Password updated.");
    }

    // Records a new sign-in and clears out this user's sessions that can no longer be used.
    public async Task<SignedIn> StartSessionAsync(User user, ClientInfo client)
    {
        var now = DateTime.UtcNow;
        await db.UserSessions
            .Where(s => s.UserId == user.Id && (s.ExpiresAt <= now || s.RevokedAt != null))
            .ExecuteDeleteAsync();

        var session = new UserSession
        {
            UserId = user.Id,
            CreatedAt = now,
            ExpiresAt = tokens.NewExpiry(),
            IpAddress = client.IpAddress,
            UserAgent = client.UserAgent.Length > 300 ? client.UserAgent[..300] : client.UserAgent,
        };
        db.UserSessions.Add(session);
        user.LastLoginAt = now;
        await db.SaveChangesAsync();
        return new SignedIn(user, tokens.CreateToken(user, session), session.ExpiresAt);
    }

    // Tells the person which button their account belongs to.
    public static string WrongRoleMessage(string accountRole) => accountRole switch
    {
        UserRoles.Admin => "This is an admin account. Choose Admin to sign in.",
        UserRoles.Driver => "This is a driver account. Choose Driver to sign in.",
        UserRoles.BusOwner => "This is a bus owner account. Choose Bus owner to sign in.",
        _ => "This is a commuter account. Choose Commuter to sign in.",
    };

    // Blank optional profile text is stored as null rather than an empty string.
    private static string? OptionalText(string value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool IsEmailClash(DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } pg && pg.ConstraintName?.Contains("email") == true;
}
