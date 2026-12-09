using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using SmartCommute.Server.Data;
using SmartCommute.Server.Models;
using SmartCommute.Server.Services;

namespace SmartCommute.Tests;

public class GoogleTokenVerifierTests
{
    private static GoogleTokenVerifier Verifier(string clientId) =>
        new(Options.Create(new GoogleSignInOptions { ClientId = clientId }), NullLogger<GoogleTokenVerifier>.Instance);

    [Fact]
    public async Task Without_a_client_id_Google_sign_in_is_off()
    {
        var verifier = Verifier("");
        Assert.False(verifier.Configured);
        Assert.Null(await verifier.VerifyAsync("anything"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not-a-token")]
    [InlineData("a.b.c")]
    public async Task Anything_that_is_not_a_Google_ID_token_is_refused(string token)
    {
        var verifier = Verifier("123-abc.apps.googleusercontent.com");
        Assert.True(verifier.Configured);
        Assert.Null(await verifier.VerifyAsync(token));
    }
}

// "Continue with Google" end to end, with Google itself replaced: the fake verifier accepts tokens of the form
// "ok|email|name" and refuses everything else.
[Collection(ServerCollection.Name)]
public class GoogleSignInTests(TestServerFixture server)
{
    private sealed class FakeGoogle : IGoogleTokenVerifier
    {
        public bool Configured => true;
        public Task<GoogleIdentity?> VerifyAsync(string idToken)
        {
            var parts = idToken.Split('|');
            return Task.FromResult(parts is ["ok", var email, var name]
                ? new GoogleIdentity("sub-" + email, email, true, name)
                : parts is ["unverified", var other] ? new GoogleIdentity("sub-" + other, other, false, "X") : null);
        }
    }

    private void RequireServer() => Skip.If(server.Factory is null, server.SkipReason);

    private HttpClient Visitor()
    {
        var client = server.Factory!.WithWebHostBuilder(b => b.ConfigureTestServices(s => s.AddSingleton<IGoogleTokenVerifier, FakeGoogle>())).CreateClient();
        client.DefaultRequestHeaders.Add("X-Forwarded-For", $"10.{Random.Shared.Next(256)}.{Random.Shared.Next(256)}.{Random.Shared.Next(1, 255)}");
        return client;
    }

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    [SkippableFact]
    public async Task A_new_Google_user_gets_an_account_with_the_chosen_role_and_signs_in_to_it_again()
    {
        RequireServer();
        var email = $"{Guid.NewGuid():N}@gmail.test";

        var first = await Visitor().PostAsJsonAsync("/auth/google", new { credential = $"ok|{email}|Rahim Ahmed", role = "driver" });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        var json = await JsonOf(first);
        Assert.True(json.GetProperty("created").GetBoolean());
        Assert.Equal("driver", json.GetProperty("user").GetProperty("role").GetString());
        Assert.Equal("Rahim Ahmed", json.GetProperty("user").GetProperty("name").GetString());
        Assert.False(string.IsNullOrEmpty(json.GetProperty("token").GetString()));

        // The same Google account again: the same account, not a second one.
        var again = await Visitor().PostAsJsonAsync("/auth/google", new { credential = $"ok|{email}|Rahim Ahmed", role = "driver" });
        Assert.Equal(HttpStatusCode.OK, again.StatusCode);
        Assert.False((await JsonOf(again)).GetProperty("created").GetBoolean());
        await using var scope = server.Scope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<AppDbContext>().Users.CountAsync(u => u.Email == email));
    }

    [SkippableFact]
    public async Task An_existing_account_must_use_its_own_role_and_admins_cannot_use_Google()
    {
        RequireServer();
        var (commuter, _) = await server.CreateUserAsync();
        var wrongRole = await Visitor().PostAsJsonAsync("/auth/google", new { credential = $"ok|{commuter.Email}|X", role = "driver" });
        Assert.Equal(HttpStatusCode.Forbidden, wrongRole.StatusCode);
        var rightRole = await Visitor().PostAsJsonAsync("/auth/google", new { credential = $"ok|{commuter.Email}|X", role = "commuter" });
        Assert.Equal(HttpStatusCode.OK, rightRole.StatusCode);

        var (admin, _) = await server.CreateAdminAsync();
        var asAdmin = await Visitor().PostAsJsonAsync("/auth/google", new { credential = $"ok|{admin.Email}|X" });
        Assert.Equal(HttpStatusCode.Forbidden, asAdmin.StatusCode);
    }

    [SkippableFact]
    public async Task Bad_tokens_unverified_emails_and_admin_roles_are_refused()
    {
        RequireServer();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Visitor().PostAsJsonAsync("/auth/google", new { credential = "forged" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Visitor().PostAsJsonAsync("/auth/google", new { credential = $"unverified|{Guid.NewGuid():N}@gmail.test" })).StatusCode);
        Assert.Equal(HttpStatusCode.BadRequest,
            (await Visitor().PostAsJsonAsync("/auth/google", new { credential = $"ok|{Guid.NewGuid():N}@gmail.test|X", role = UserRoles.Admin })).StatusCode);
    }
}
