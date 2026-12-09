using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartCommute.Server.Data;
using SmartCommute.Server.Models;
using SmartCommute.Server.Services;

namespace SmartCommute.Tests;

public class EmailCodeUnitTests
{
    [Fact]
    public void Codes_are_six_digits_and_their_hash_depends_on_the_row()
    {
        for (var i = 0; i < 200; i++)
        {
            Assert.Matches("^[0-9]{6}$", EmailCodeResetService.NewCode());
        }
        var a = Guid.NewGuid();
        Assert.Equal(EmailCodeResetService.Hash(a, "123456"), EmailCodeResetService.Hash(a, "123456"));
        Assert.NotEqual(EmailCodeResetService.Hash(a, "123456"), EmailCodeResetService.Hash(Guid.NewGuid(), "123456"));
        Assert.NotEqual(EmailCodeResetService.Hash(a, "123456"), EmailCodeResetService.Hash(a, "123457"));
    }

    [Fact]
    public void The_email_carries_the_code_and_is_valid_MIME_with_safe_headers()
    {
        var user = new User { Name = "Rahim <b>Ahmed</b>", Email = "rahim@test.local" };
        var message = EmailCodeResetService.CodeEmail(user, "482913");
        Assert.Contains("482913", message.Subject);
        Assert.Contains("482913", message.Text);
        Assert.Contains("482913", message.Html);
        Assert.DoesNotContain("<b>Ahmed", message.Html);

        var mime = Mime.Build("SmartCommute", "sender@gmail.test", message with { To = "rahim@test.local\r\nBcc: evil@test.local" });
        var headers = mime[..mime.IndexOf("\r\n\r\n", StringComparison.Ordinal)];
        Assert.DoesNotContain("\r\nBcc:", headers);
        Assert.Contains("From: =?UTF-8?B?", headers);
        Assert.Contains("<sender@gmail.test>", headers);
        var subject = Regex.Match(headers, @"Subject: =\?UTF-8\?B\?([^?]+)\?=").Groups[1].Value;
        Assert.Equal(message.Subject, Encoding.UTF8.GetString(Convert.FromBase64String(subject)));
        Assert.Contains("Content-Type: text/plain; charset=UTF-8", mime);
        Assert.Contains("Content-Type: text/html; charset=UTF-8", mime);
        Assert.Equal("-_8", GmailEmailSender.Base64Url([0xFB, 0xFF]));
    }
}

// The whole "Get a code by email" flow, with Gmail replaced by a sender that keeps the messages.
[Collection(ServerCollection.Name)]
public class EmailCodeResetTests(TestServerFixture server)
{
    private sealed class Outbox : IEmailSender
    {
        public bool Configured { get; init; } = true;
        public ConcurrentQueue<EmailMessage> Sent { get; } = new();
        public Task<bool> SendAsync(EmailMessage message, CancellationToken ct = default) { Sent.Enqueue(message); return Task.FromResult(true); }
        public string LastCodeFor(string to) => Regex.Match(Sent.Last(m => m.To == to).Subject, @"\d{6}").Value;
    }

    private void RequireServer() => Skip.If(server.Factory is null, server.SkipReason);

    private HttpClient Visitor(Outbox outbox)
    {
        var client = server.Factory!.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IEmailSender>(outbox))).CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", $"10.{Random.Shared.Next(256)}.{Random.Shared.Next(256)}.{Random.Shared.Next(1, 255)}");
        return client;
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    [SkippableFact]
    public async Task A_code_from_the_email_sets_a_new_password_and_signs_in()
    {
        RequireServer();
        var outbox = new Outbox();
        var visitor = Visitor(outbox);
        var (user, oldSession) = await server.CreateUserAsync();

        var sent = await visitor.PostAsJsonAsync("/auth/forgot-password/email-code", new { email = user.Email.ToUpperInvariant() });
        Assert.Equal(HttpStatusCode.OK, sent.StatusCode);
        Assert.Equal(60, (await JsonOf(sent)).GetProperty("resendAfterSeconds").GetInt32());
        var code = outbox.LastCodeFor(user.Email);

        // A wrong code uses a try and says how many are left.
        var wrong = code == "000000" ? "111111" : "000000";
        var bad = await visitor.PostAsJsonAsync("/auth/forgot-password/email-code/check", new { email = user.Email, code = wrong });
        Assert.Equal(HttpStatusCode.BadRequest, bad.StatusCode);
        Assert.Contains("4 tries left", (await JsonOf(bad)).GetProperty("message").GetString());

        Assert.Equal(HttpStatusCode.OK, (await visitor.PostAsJsonAsync("/auth/forgot-password/email-code/check", new { email = user.Email, code })).StatusCode);
        var reset = await visitor.PostAsJsonAsync("/auth/forgot-password/email-code/reset", new { email = user.Email, code, password = "fresh123", confirmPassword = "fresh123" });
        Assert.Equal(HttpStatusCode.OK, reset.StatusCode);
        Assert.False(string.IsNullOrEmpty((await JsonOf(reset)).GetProperty("token").GetString()));

        // The old session ends, the new password works, and the code cannot be used again.
        Assert.Equal(HttpStatusCode.Unauthorized, (await oldSession.GetAsync("/auth/validate")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await visitor.PostAsJsonAsync("/auth/login", new { email = user.Email, password = "fresh123", role = user.Role })).StatusCode);
        var again = await visitor.PostAsJsonAsync("/auth/forgot-password/email-code/reset", new { email = user.Email, code, password = "other123", confirmPassword = "other123" });
        Assert.Equal(HttpStatusCode.BadRequest, again.StatusCode);
    }

    [SkippableFact]
    public async Task Unknown_emails_get_the_same_answer_and_no_mail_and_resending_waits_a_minute()
    {
        RequireServer();
        var outbox = new Outbox();
        var visitor = Visitor(outbox);
        var unknown = await visitor.PostAsJsonAsync("/auth/forgot-password/email-code", new { email = $"{Guid.NewGuid():N}@nobody.test" });
        Assert.Equal(HttpStatusCode.OK, unknown.StatusCode);
        Assert.Equal(EmailCodeResetService.SentMessage, (await JsonOf(unknown)).GetProperty("message").GetString());
        Assert.Empty(outbox.Sent);

        var (user, _) = await server.CreateUserAsync();
        await visitor.PostAsJsonAsync("/auth/forgot-password/email-code", new { email = user.Email });
        await visitor.PostAsJsonAsync("/auth/forgot-password/email-code", new { email = user.Email });
        Assert.Single(outbox.Sent);

        var (admin, _) = await server.CreateAdminAsync();
        await visitor.PostAsJsonAsync("/auth/forgot-password/email-code", new { email = admin.Email });
        Assert.Single(outbox.Sent);
    }

    [SkippableFact]
    public async Task Five_wrong_codes_end_the_code_and_a_mismatched_password_is_refused()
    {
        RequireServer();
        var outbox = new Outbox();
        var visitor = Visitor(outbox);
        var (user, _) = await server.CreateUserAsync();
        await visitor.PostAsJsonAsync("/auth/forgot-password/email-code", new { email = user.Email });
        var code = outbox.LastCodeFor(user.Email);

        var mismatch = await visitor.PostAsJsonAsync("/auth/forgot-password/email-code/reset", new { email = user.Email, code, password = "fresh123", confirmPassword = "fresh124" });
        Assert.Equal(HttpStatusCode.BadRequest, mismatch.StatusCode);

        var wrong = code == "000000" ? "111111" : "000000";
        for (var i = 0; i < EmailCodeResetService.MaxAttempts; i++)
        {
            await visitor.PostAsJsonAsync("/auth/forgot-password/email-code/check", new { email = user.Email, code = wrong });
        }
        var right = await visitor.PostAsJsonAsync("/auth/forgot-password/email-code/check", new { email = user.Email, code });
        Assert.Equal(HttpStatusCode.BadRequest, right.StatusCode);
        Assert.Contains("ask for a new code", (await JsonOf(right)).GetProperty("message").GetString());

        await using var scope = server.Scope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        Assert.Equal(EmailCodeResetService.MaxAttempts, (await db.PasswordResetCodes.SingleAsync(c => c.UserId == user.Id)).Attempts);
    }

    [SkippableFact]
    public async Task Without_email_set_up_the_server_says_so()
    {
        RequireServer();
        var response = await Visitor(new Outbox { Configured = false }).PostAsJsonAsync("/auth/forgot-password/email-code", new { email = "someone@test.local" });
        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
    }
}
