using System.Net;
using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using SmartCommute.Server.Data;
using SmartCommute.Server.Models;

namespace SmartCommute.Server.Services;

// "Forgot password → Get a code by email". A 6-digit code is emailed to the account; typing it back lets the person
// choose a new password, and they are signed in. Only a hash of the code is stored. The answer to "send me a code"
// is the same whether or not the email has an account, so this cannot be used to find out who is registered.
public class EmailCodeResetService(AppDbContext db, IEmailSender email, AccountService accounts, ILogger<EmailCodeResetService> logger)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ResendAfter = TimeSpan.FromSeconds(60);
    public const int MaxAttempts = 5;
    // Codes one account, or one client address, can ask for in an hour.
    public const int MaxPerHour = 5;
    public const int MaxPerHourPerAddress = 20;

    public const string SentMessage = "If an account uses this email, we have sent a 6-digit code to it. It works for 10 minutes.";
    public const string ExpiredMessage = "This code has expired or was replaced. Please ask for a new code.";
    public const string NotSetUpMessage = "Email codes are not set up on this server yet. Please use Ask the admin.";

    public bool Configured => email.Configured;

    public static string NewCode() => RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6");

    public static string Hash(Guid id, string code) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes($"{id:N}:{code}"))).ToLowerInvariant();

    // Emails a new code, if the address belongs to an account (not an admin) that has not asked too often.
    public async Task<ServiceResult<bool>> RequestAsync(string address, string? ip, DateTime? nowUtc = null)
    {
        if (!email.Configured)
        {
            return new(StatusCodes.Status503ServiceUnavailable, NotSetUpMessage);
        }
        var now = nowUtc ?? DateTime.UtcNow;
        var normalized = address.Trim().ToLowerInvariant();
        var hourAgo = now.AddHours(-1);
        if (ip is not null && await db.PasswordResetCodes.CountAsync(c => c.RequestIp == ip && c.CreatedAt > hourAgo) >= MaxPerHourPerAddress)
        {
            return new(StatusCodes.Status429TooManyRequests, "Too many codes were asked for from this device. Please try again later.");
        }

        var user = await db.Users.FirstOrDefaultAsync(u => u.Email == normalized);
        if (user is null || user.Role == UserRoles.Admin)
        {
            return ServiceResult<bool>.Ok(false, SentMessage);
        }
        var recent = await db.PasswordResetCodes.Where(c => c.UserId == user.Id && c.CreatedAt > hourAgo).Select(c => c.CreatedAt).ToListAsync();
        if (recent.Count >= MaxPerHour || recent.Any(t => t > now - ResendAfter))
        {
            // Asked again too soon: the code already sent still works.
            return ServiceResult<bool>.Ok(false, SentMessage);
        }

        // A new code replaces any earlier one.
        await db.PasswordResetCodes.Where(c => c.UserId == user.Id && c.UsedAt == null)
            .ExecuteUpdateAsync(s => s.SetProperty(c => c.UsedAt, now));
        var code = NewCode();
        var row = new PasswordResetCode { Id = Guid.NewGuid(), UserId = user.Id, RequestIp = ip, CreatedAt = now, ExpiresAt = now + Lifetime };
        row.CodeHash = Hash(row.Id, code);
        db.PasswordResetCodes.Add(row);
        await db.SaveChangesAsync();

        if (!await email.SendAsync(CodeEmail(user, code)))
        {
            db.PasswordResetCodes.Remove(row);
            await db.SaveChangesAsync();
            return new(StatusCodes.Status502BadGateway, "We could not send the email right now. Please try again in a minute, or use Ask the admin.");
        }
        logger.LogInformation("Sent a password reset code to user {UserId}.", user.Id);
        return ServiceResult<bool>.Ok(true, SentMessage);
    }

    // Checks a code without using it up, so the form can move on to the new password. Wrong codes count as tries.
    public async Task<ServiceResult<bool>> CheckAsync(string address, string code, DateTime? nowUtc = null)
    {
        var (row, problem) = await MatchAsync(address, code, nowUtc ?? DateTime.UtcNow);
        return row is null ? problem!.As<bool>() : ServiceResult<bool>.Ok(true, "Code accepted. Choose your new password.");
    }

    // Sets the new password with a correct code, ends every other session, and signs the person in.
    public async Task<ServiceResult<SignedIn>> ResetAsync(string address, string code, string newPassword, ClientInfo client, DateTime? nowUtc = null)
    {
        if (PasswordHashing.IsTooLong(newPassword))
        {
            return ServiceResult<SignedIn>.BadRequest("Password is too long. Use at most 72 characters.");
        }
        var now = nowUtc ?? DateTime.UtcNow;
        var (row, problem) = await MatchAsync(address, code, now);
        if (row is null)
        {
            return problem!.As<SignedIn>();
        }
        var user = row.User!;
        row.UsedAt = now;
        user.PasswordHash = PasswordHashing.Hash(newPassword);
        user.MustChangePassword = false;
        user.TemporaryPasswordExpiresAt = null;
        user.UpdatedAt = now;
        await db.SaveChangesAsync();
        await TemporaryPasswords.RevokeSessionsAsync(db, user.Id);
        // A request to the admin is no longer needed.
        await db.PasswordResetRequests
            .Where(r => r.UserId == user.Id && (r.Status == PasswordResetStatuses.Pending || r.Status == PasswordResetStatuses.Sent))
            .ExecuteUpdateAsync(s => s
                .SetProperty(r => r.Status, PasswordResetStatuses.Completed)
                .SetProperty(r => r.AdminNote, "Reset with an email code.")
                .SetProperty(r => r.CompletedAt, now));
        return ServiceResult<SignedIn>.Ok(await accounts.StartSessionAsync(user, client), "Your password has been changed. You are signed in.");
    }

    // The account's current code, if this one matches it. A wrong code uses up a try.
    private async Task<(PasswordResetCode? Row, ServiceResult<bool>? Problem)> MatchAsync(string address, string code, DateTime now)
    {
        var normalized = address.Trim().ToLowerInvariant();
        code = new string((code ?? "").Where(char.IsDigit).ToArray());
        var row = await db.PasswordResetCodes.Include(c => c.User)
            .Where(c => c.User!.Email == normalized && c.UsedAt == null)
            .OrderByDescending(c => c.CreatedAt)
            .FirstOrDefaultAsync();
        if (row is null || row.ExpiresAt <= now || row.User!.Role == UserRoles.Admin)
        {
            return (null, ServiceResult<bool>.BadRequest(ExpiredMessage));
        }
        if (row.Attempts >= MaxAttempts)
        {
            return (null, ServiceResult<bool>.BadRequest("Too many wrong codes. Please ask for a new code."));
        }
        var matches = code.Length == 6 && CryptographicOperations.FixedTimeEquals(
            Encoding.ASCII.GetBytes(row.CodeHash), Encoding.ASCII.GetBytes(Hash(row.Id, code)));
        if (!matches)
        {
            row.Attempts++;
            await db.SaveChangesAsync();
            var left = MaxAttempts - row.Attempts;
            return (null, ServiceResult<bool>.BadRequest(left > 0
                ? $"That code is not right. {left} {(left == 1 ? "try" : "tries")} left."
                : "Too many wrong codes. Please ask for a new code."));
        }
        return (row, null);
    }

    public static EmailMessage CodeEmail(User user, string code)
    {
        var first = (user.Name ?? "").Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? "there";
        var text = $"""
            Hi {first},

            Your SmartCommute password reset code is: {code}

            It works for 10 minutes. Type it on the "Reset your password" screen, then choose a new password.

            If you did not ask for this, ignore this email: your password stays the same. Never share this code with anyone.

            — SmartCommute Dhaka
            """;
        var name = WebUtility.HtmlEncode(first);
        var html = $"""
            <!DOCTYPE html>
            <html><body style="margin:0;padding:24px;background:#f1f5f3;font-family:Segoe UI,Arial,sans-serif;color:#17312a">
              <table role="presentation" width="100%" cellpadding="0" cellspacing="0"><tr><td align="center">
                <table role="presentation" width="100%" cellpadding="0" cellspacing="0" style="max-width:460px;background:#ffffff;border-radius:16px;overflow:hidden;border:1px solid #d7e4de">
                  <tr><td style="background:#0f5b45;padding:18px 24px;color:#ffffff;font-size:20px;font-weight:700">SmartCommute</td></tr>
                  <tr><td style="padding:24px">
                    <p style="margin:0 0 12px;font-size:16px">Hi {name},</p>
                    <p style="margin:0 0 18px;font-size:15px;line-height:1.5">Use this code to reset your SmartCommute password:</p>
                    <p style="margin:0 0 18px;text-align:center"><span style="display:inline-block;padding:14px 22px;border-radius:12px;background:#e8f5ef;border:1px solid #9fd3bd;font-size:32px;font-weight:800;letter-spacing:8px;color:#0f5b45">{code}</span></p>
                    <p style="margin:0 0 10px;font-size:14px;line-height:1.5">It works for <b>10 minutes</b>. Type it on the “Reset your password” screen, then choose a new password.</p>
                    <p style="margin:0;font-size:13px;line-height:1.5;color:#5b6f68">If you did not ask for this, ignore this email: your password stays the same. Never share this code with anyone.</p>
                  </td></tr>
                </table>
                <p style="margin:14px 0 0;font-size:12px;color:#7a8c86">SmartCommute Dhaka</p>
              </td></tr></table>
            </body></html>
            """;
        return new EmailMessage(user.Email, $"{code} is your SmartCommute password reset code", text, html);
    }
}
