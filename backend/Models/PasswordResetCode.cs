using System.ComponentModel.DataAnnotations;

namespace SmartCommute.Server.Models;

// A 6-digit code emailed to someone who forgot their password ("Get a code by email"). Only a hash of the code is
// kept. It works once, for a few minutes, and only for a few tries (EmailCodeResetService).
public class PasswordResetCode
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public User? User { get; set; }

    // SHA-256 (hex) of the code together with this row's id.
    [MaxLength(64)]
    public string CodeHash { get; set; } = "";

    // Wrong codes typed for this one; it stops working at EmailCodeResetService.MaxAttempts.
    public int Attempts { get; set; }

    // The address that asked for it, to limit how many codes one client can ask for.
    [MaxLength(64)]
    public string? RequestIp { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime ExpiresAt { get; set; }
    // Set when the password was changed with it, or when a newer code replaced it.
    public DateTime? UsedAt { get; set; }
}
