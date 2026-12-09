using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;

namespace SmartCommute.Server.Services;

public record EmailMessage(string To, string Subject, string Text, string Html);

// Sends email. An interface so tests can catch the messages instead of sending them.
public interface IEmailSender
{
    bool Configured { get; }

    // True once the message was handed over for delivery.
    Task<bool> SendAsync(EmailMessage message, CancellationToken ct = default);
}

// Sends from a Gmail account through the Gmail API (HTTPS), using a refresh token for that account. The short-lived
// access token it trades the refresh token for is kept until shortly before it expires.
public class GmailEmailSender(IHttpClientFactory httpClients, IOptions<EmailOptions> options, ILogger<GmailEmailSender> logger) : IEmailSender
{
    private const string TokenUrl = "https://oauth2.googleapis.com/token";
    private const string SendUrl = "https://gmail.googleapis.com/gmail/v1/users/me/messages/send";

    private readonly SemaphoreSlim tokenLock = new(1, 1);
    private string? accessToken;
    private DateTime accessTokenExpiresAt;

    private EmailOptions Settings => options.Value;

    public bool Configured => !string.IsNullOrWhiteSpace(Settings.From) && !string.IsNullOrWhiteSpace(Settings.GmailClientId)
        && !string.IsNullOrWhiteSpace(Settings.GmailClientSecret) && !string.IsNullOrWhiteSpace(Settings.GmailRefreshToken);

    public async Task<bool> SendAsync(EmailMessage message, CancellationToken ct = default)
    {
        if (!Configured)
        {
            logger.LogWarning("Email is not set up (Email section), so a message to {To} was not sent.", message.To);
            return false;
        }
        try
        {
            var http = httpClients.CreateClient(nameof(GmailEmailSender));
            for (var attempt = 0; attempt < 2; attempt++)
            {
                var token = await AccessTokenAsync(http, forceNew: attempt > 0, ct);
                if (token is null)
                {
                    return false;
                }
                using var request = new HttpRequestMessage(HttpMethod.Post, SendUrl)
                {
                    Content = JsonContent(new { raw = Base64Url(Encoding.UTF8.GetBytes(Mime.Build(Settings.FromName, Settings.From.Trim(), message))) }),
                };
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                using var response = await http.SendAsync(request, ct);
                if (response.IsSuccessStatusCode)
                {
                    return true;
                }
                // An access token Google no longer accepts: get a new one and try once more.
                if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized && attempt == 0)
                {
                    continue;
                }
                logger.LogError("Gmail refused to send to {To}: {Status} {Body}", message.To, (int)response.StatusCode, await response.Content.ReadAsStringAsync(ct));
                return false;
            }
            return false;
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException)
        {
            logger.LogError(ex, "Could not reach Gmail to send to {To}.", message.To);
            return false;
        }
    }

    private async Task<string?> AccessTokenAsync(HttpClient http, bool forceNew, CancellationToken ct)
    {
        await tokenLock.WaitAsync(ct);
        try
        {
            if (!forceNew && accessToken is not null && DateTime.UtcNow < accessTokenExpiresAt)
            {
                return accessToken;
            }
            using var response = await http.PostAsync(TokenUrl, new FormUrlEncodedContent(new Dictionary<string, string>
            {
                ["client_id"] = Settings.GmailClientId.Trim(),
                ["client_secret"] = Settings.GmailClientSecret.Trim(),
                ["refresh_token"] = Settings.GmailRefreshToken.Trim(),
                ["grant_type"] = "refresh_token",
            }), ct);
            var body = await response.Content.ReadAsStringAsync(ct);
            if (!response.IsSuccessStatusCode)
            {
                // invalid_grant: the refresh token was revoked or has expired; make a new one in the OAuth Playground.
                logger.LogError("Google refused the Gmail refresh token: {Status} {Body}", (int)response.StatusCode, body);
                return null;
            }
            using var json = JsonDocument.Parse(body);
            accessToken = json.RootElement.GetProperty("access_token").GetString();
            var lifetime = json.RootElement.TryGetProperty("expires_in", out var seconds) ? seconds.GetInt32() : 3600;
            accessTokenExpiresAt = DateTime.UtcNow.AddSeconds(Math.Max(60, lifetime - 120));
            return accessToken;
        }
        finally
        {
            tokenLock.Release();
        }
    }

    private static StringContent JsonContent(object value) =>
        new(JsonSerializer.Serialize(value), Encoding.UTF8, "application/json");

    public static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

// A plain-text and HTML email in MIME form, as the Gmail API takes it. Non-ASCII text (Bangla) is base64 encoded.
public static class Mime
{
    public static string Build(string fromName, string fromAddress, EmailMessage message)
    {
        var boundary = "sc-" + Guid.NewGuid().ToString("N");
        var b = new StringBuilder();
        b.Append("From: ").Append(Word(fromName)).Append(" <").Append(Clean(fromAddress)).Append(">\r\n");
        b.Append("To: ").Append(Clean(message.To)).Append("\r\n");
        b.Append("Subject: ").Append(Word(message.Subject)).Append("\r\n");
        b.Append("MIME-Version: 1.0\r\n");
        b.Append("Content-Type: multipart/alternative; boundary=\"").Append(boundary).Append("\"\r\n\r\n");
        Part(b, boundary, "text/plain", message.Text);
        Part(b, boundary, "text/html", message.Html);
        b.Append("--").Append(boundary).Append("--\r\n");
        return b.ToString();
    }

    private static void Part(StringBuilder b, string boundary, string type, string content)
    {
        b.Append("--").Append(boundary).Append("\r\n");
        b.Append("Content-Type: ").Append(type).Append("; charset=UTF-8\r\n");
        b.Append("Content-Transfer-Encoding: base64\r\n\r\n");
        b.Append(Convert.ToBase64String(Encoding.UTF8.GetBytes(content), Base64FormattingOptions.InsertLineBreaks)).Append("\r\n");
    }

    // A header value as an RFC 2047 encoded word, so any language is safe in it.
    private static string Word(string text) => $"=?UTF-8?B?{Convert.ToBase64String(Encoding.UTF8.GetBytes(Clean(text)))}?=";

    // Header values never carry line breaks (no header injection).
    private static string Clean(string text) => text.Replace("\r", "").Replace("\n", "").Trim();
}
