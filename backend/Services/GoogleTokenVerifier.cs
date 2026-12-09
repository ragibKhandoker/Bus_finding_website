using Google.Apis.Auth;
using Microsoft.Extensions.Options;

namespace SmartCommute.Server.Services;

// Who Google says signed in, read from a checked ID token.
public record GoogleIdentity(string Subject, string Email, bool EmailVerified, string? Name);

// Checks the ID token the "Continue with Google" button hands the browser. An interface so tests can stand in for
// Google.
public interface IGoogleTokenVerifier
{
    bool Configured { get; }

    // The person, or null when the token is not a valid Google ID token made for our client ID (forged, expired,
    // or made for another app).
    Task<GoogleIdentity?> VerifyAsync(string idToken);
}

public class GoogleTokenVerifier(IOptions<GoogleSignInOptions> options, ILogger<GoogleTokenVerifier> logger) : IGoogleTokenVerifier
{
    public bool Configured => !string.IsNullOrWhiteSpace(options.Value.ClientId);

    public async Task<GoogleIdentity?> VerifyAsync(string idToken)
    {
        if (!Configured || string.IsNullOrWhiteSpace(idToken))
        {
            return null;
        }
        try
        {
            // Checks Google's signature, the issuer, the expiry and that the token was made for our client ID.
            var payload = await GoogleJsonWebSignature.ValidateAsync(idToken,
                new GoogleJsonWebSignature.ValidationSettings { Audience = [options.Value.ClientId.Trim()] });
            return new GoogleIdentity(payload.Subject, payload.Email ?? "", payload.EmailVerified, payload.Name);
        }
        // A token that is not even shaped like a JWT fails while being decoded, before any check runs.
        catch (Exception ex) when (ex is InvalidJwtException or FormatException or ArgumentException or System.Text.Json.JsonException or Newtonsoft.Json.JsonException)
        {
            logger.LogInformation("Rejected a Google ID token: {Reason}", ex.Message);
            return null;
        }
    }
}
