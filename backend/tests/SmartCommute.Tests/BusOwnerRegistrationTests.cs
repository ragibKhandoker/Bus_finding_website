using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using SmartCommute.Server.Data;
using SmartCommute.Server.Models;
using SmartCommute.Server.Services;
using SmartCommute.Server.ViewModels;

namespace SmartCommute.Tests;

// Bus owner registration rules, without a database.
public class BusOwnerRuleTests
{
    private static readonly DriverVerificationOptions Defaults = new();

    private static BusOwnerRegistrationRequest Valid() => new()
    {
        OrganizationName = "Dhaka Metro Transport Ltd.", OrganizationType = "Transport Company",
        RegistrationNumber = "C-123456/2020", TradeLicenseNumber = "TRAD/DNCC/012345/2024", OfficeAddress = "House 5, Road 2, Motijheel, Dhaka",
        OrganizationPhone = "01712-345678", OrganizationEmail = "Office@DhakaMetro.test",
        RepresentativeName = "Rahim Ahmed", RepresentativePhone = "+880 1812-345678", RepresentativeEmail = "rahim@dhakametro.test",
        RepresentativeDesignation = "Managing Director", NidNumber = "1990123456789",
        Email = "owner@dhakametro.test", Password = "Owner2026", ConfirmPassword = "Owner2026", ConfirmAccuracy = true, AcceptTerms = true,
    };

    [Fact]
    public void A_complete_application_passes_and_is_cleaned()
    {
        var (org, problem) = TransportOwnerRules.CheckOrganization(Valid());
        Assert.Null(problem);
        Assert.Equal("Transport Company", org!.Type);
        Assert.Equal("C123456/2020", org.RegistrationNumber); // dashes and spaces removed, upper case
        Assert.Equal("TRAD/DNCC/012345/2024", org.TradeLicenseNumber);
        Assert.Equal("01712345678", org.Phone);
        Assert.Equal("office@dhakametro.test", org.Email);

        var (rep, repProblem) = TransportOwnerRules.CheckRepresentative(Valid(), Defaults.NidPattern);
        Assert.Null(repProblem);
        Assert.Equal("01812345678", rep!.Phone);
        Assert.Equal("1990123456789", rep.Nid);
    }

    [Fact]
    public void Organisation_type_must_be_one_of_the_three()
    {
        var r = Valid();
        r.OrganizationType = "bus owners' association"; // any case is accepted and stored in the canonical spelling
        Assert.Equal("Bus Owners' Association", TransportOwnerRules.CheckOrganization(r).Value!.Type);
        r.OrganizationType = "Government";
        Assert.NotNull(TransportOwnerRules.CheckOrganization(r).Problem);
    }

    [Fact]
    public void An_individual_owner_may_leave_both_numbers_empty_but_a_company_needs_a_trade_licence()
    {
        var r = Valid();
        r.OrganizationType = "Individual Bus Owner";
        r.RegistrationNumber = " ";
        r.TradeLicenseNumber = null;
        var (org, problem) = TransportOwnerRules.CheckOrganization(r);
        Assert.Null(problem);
        Assert.Null(org!.RegistrationNumber);
        Assert.Null(org.TradeLicenseNumber);
        Assert.Equal(["representative_id"], TransportOwnerRules.RequiredDocuments(org));

        r.OrganizationType = "Transport Company";
        Assert.Contains("trade licence number", TransportOwnerRules.CheckOrganization(r).Problem);
    }

    [Fact]
    public void Documents_are_required_for_the_numbers_given()
    {
        var (org, _) = TransportOwnerRules.CheckOrganization(Valid());
        Assert.Equal(["representative_id", "trade_license", "registration_certificate"], TransportOwnerRules.RequiredDocuments(org!));
    }

    [Theory]
    [InlineData(nameof(BusOwnerRegistrationRequest.OrganizationName), "A")]
    [InlineData(nameof(BusOwnerRegistrationRequest.OrganizationPhone), "12345")]
    [InlineData(nameof(BusOwnerRegistrationRequest.OrganizationEmail), "not-an-email")]
    [InlineData(nameof(BusOwnerRegistrationRequest.OfficeAddress), "Dh")]
    [InlineData(nameof(BusOwnerRegistrationRequest.TradeLicenseNumber), "X")]
    [InlineData(nameof(BusOwnerRegistrationRequest.RegistrationNumber), "!!@@##")]
    public void Invalid_organisation_details_are_refused(string field, string value)
    {
        var r = Valid();
        typeof(BusOwnerRegistrationRequest).GetProperty(field)!.SetValue(r, value);
        Assert.NotNull(TransportOwnerRules.CheckOrganization(r).Problem);
    }

    [Theory]
    [InlineData(nameof(BusOwnerRegistrationRequest.RepresentativeName), "")]
    [InlineData(nameof(BusOwnerRegistrationRequest.RepresentativePhone), "01212345678")]
    [InlineData(nameof(BusOwnerRegistrationRequest.RepresentativeEmail), "rahim@")]
    [InlineData(nameof(BusOwnerRegistrationRequest.RepresentativeDesignation), "")]
    [InlineData(nameof(BusOwnerRegistrationRequest.NidNumber), "12345")]
    [InlineData(nameof(BusOwnerRegistrationRequest.NidNumber), "")]
    public void Invalid_representative_details_are_refused(string field, string value)
    {
        var r = Valid();
        typeof(BusOwnerRegistrationRequest).GetProperty(field)!.SetValue(r, value);
        Assert.NotNull(TransportOwnerRules.CheckRepresentative(r, Defaults.NidPattern).Problem);
    }

    private const string Png = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=";

    [Fact]
    public void Document_checks_need_real_images_of_known_types()
    {
        string[] required = ["representative_id", "trade_license"];
        Assert.Null(TransportOwnerRules.CheckDocuments(new() { ["representative_id"] = Png, ["trade_license"] = Png, ["organization_logo"] = Png }, required, 1024).Problem);
        Assert.Contains("trade licence", TransportOwnerRules.CheckDocuments(new() { ["representative_id"] = Png }, required, 1024).Problem);
        Assert.Equal("Unknown document type.", TransportOwnerRules.CheckDocuments(new() { ["representative_id"] = Png, ["trade_license"] = Png, ["nid_front"] = Png }, required, 1024).Problem);
        // A GIF (or anything that is not JPEG, PNG or WebP) is refused.
        Assert.NotNull(TransportOwnerRules.CheckDocuments(new() { ["representative_id"] = "data:image/gif;base64,R0lGODlhAQABAAAAACw=", ["trade_license"] = Png }, required, 1024).Problem);
        // Declared PNG but the bytes are not one.
        Assert.NotNull(TransportOwnerRules.CheckDocuments(new() { ["representative_id"] = "data:image/png;base64,aGVsbG8gd29ybGQ=", ["trade_license"] = Png }, required, 1024).Problem);
    }

    [Fact]
    public void Only_a_pending_application_can_be_decided_once()
    {
        Assert.True(TransportOwnerStatus.AdminCanMove("PENDING", "APPROVED"));
        Assert.True(TransportOwnerStatus.AdminCanMove("PENDING", "REJECTED"));
        Assert.False(TransportOwnerStatus.AdminCanMove("APPROVED", "REJECTED"));
        Assert.False(TransportOwnerStatus.AdminCanMove("REJECTED", "APPROVED"));
        Assert.False(TransportOwnerStatus.AdminCanMove("PENDING", "PENDING"));
    }

    [Fact]
    public void Bus_owners_and_drivers_sign_up_with_the_basic_form_but_admins_cannot()
    {
        Assert.Contains(UserRoles.BusOwner, UserRoles.SelfAssignable);
        Assert.Contains(UserRoles.Driver, UserRoles.SelfAssignable);
        Assert.DoesNotContain(UserRoles.Admin, UserRoles.SelfAssignable);
        Assert.Contains(UserRoles.BusOwner, UserRoles.All);
        Assert.Equal("This is a bus owner account. Choose Bus owner to sign in.", AccountService.WrongRoleMessage(UserRoles.BusOwner));
    }

    [Fact]
    public void Views_never_contain_the_full_NID()
    {
        var owner = new TransportOwner
        {
            Id = Guid.NewGuid(), UserId = Guid.NewGuid(), OrganizationName = "X", OrganizationType = "Transport Company",
            NidNumberEncrypted = "enc", NidNumberLast4 = "6789", VerificationStatus = TransportOwnerStatus.Pending,
            Documents = [new TransportOwnerDocument { DocumentType = "representative_id", ContentType = "image/png" }],
        };
        var json = JsonSerializer.Serialize(BusOwnerApplicationViewModel.From(owner, forAdmin: true));
        Assert.DoesNotContain("enc", json);
        Assert.Contains("6789", json);
        Assert.Contains("/api/admin/bus-owners/", json);
        // The owner's own view links to their own document endpoint and offers no decisions.
        var mine = BusOwnerApplicationViewModel.From(owner, forAdmin: false);
        Assert.Empty(mine.AllowedActions);
        Assert.StartsWith("/api/bus-owner-registration/documents/", mine.Documents[0].Url);
    }
}

// Bus owner registration end to end against PostgreSQL (skipped without SMARTCOMMUTE_TEST_DB).
[Collection(ServerCollection.Name)]
public class BusOwnerRegistrationFlowTests(TestServerFixture server)
{
    private void RequireServer() => Skip.If(server.Factory is null, server.SkipReason);

    private const string Png = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=";

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private HttpClient Visitor(string? token = null)
    {
        var client = server.ClientFor(token);
        client.DefaultRequestHeaders.Add("X-Forwarded-For", $"10.{Random.Shared.Next(256)}.{Random.Shared.Next(256)}.{Random.Shared.Next(1, 255)}");
        return client;
    }

    private static string Digits(int count) => string.Concat(Enumerable.Range(0, count).Select(_ => Random.Shared.Next(10)));

    private static Dictionary<string, object?> Application(Action<Dictionary<string, object?>>? change = null)
    {
        var body = new Dictionary<string, object?>
        {
            ["organizationName"] = "Test Paribahan", ["organizationType"] = "Transport Company",
            ["registrationNumber"] = $"REG{Digits(8)}", ["tradeLicenseNumber"] = $"TL{Digits(8)}", ["officeAddress"] = "House 1, Road 1, Gulshan",
            ["organizationPhone"] = "01712345678", ["organizationEmail"] = "office@paribahan.test",
            ["representativeName"] = "Rahim Ahmed", ["representativePhone"] = "01812345678", ["representativeEmail"] = "rahim@paribahan.test",
            ["representativeDesignation"] = "Managing Director", ["nidNumber"] = Digits(10),
            ["email"] = $"{Guid.NewGuid():N}@owner.test", ["password"] = "Owner2026", ["confirmPassword"] = "Owner2026",
            ["confirmAccuracy"] = true, ["acceptTerms"] = true,
            ["documents"] = new Dictionary<string, string> { ["trade_license"] = Png, ["registration_certificate"] = Png, ["representative_id"] = Png },
            // Things a client might try to set for itself; the server must ignore them.
            ["role"] = "admin", ["verificationStatus"] = "APPROVED", ["userId"] = Guid.NewGuid(),
        };
        change?.Invoke(body);
        return body;
    }

    private async Task<(Guid UserId, HttpClient Client, JsonElement Body, Dictionary<string, object?> Sent)> RegisterAsync(Action<Dictionary<string, object?>>? change = null)
    {
        var sent = Application(change);
        var response = await Visitor().PostAsJsonAsync("/api/bus-owner-registration/register", sent);
        var json = await JsonOf(response);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json.ToString());
        var token = json.GetProperty("token").GetString()!;
        return (Guid.Parse(json.GetProperty("user").GetProperty("_id").GetString()!), server.ClientFor(token), json, sent);
    }

    [SkippableFact]
    public async Task Registration_creates_a_pending_bus_owner_that_can_sign_in()
    {
        RequireServer();
        var nid = Digits(17);
        var (userId, client, body, sent) = await RegisterAsync(b => b["nidNumber"] = nid);
        Assert.Equal("bus_owner", body.GetProperty("user").GetProperty("role").GetString());
        Assert.Equal("PENDING", body.GetProperty("data").GetProperty("verificationStatus").GetString());
        Assert.StartsWith("BOW-", body.GetProperty("data").GetProperty("applicationCode").GetString());

        await using (var scope = server.Scope())
        {
            var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
            var owner = await db.TransportOwners.Include(o => o.Documents).Include(o => o.History).AsNoTracking().SingleAsync(o => o.UserId == userId);
            Assert.Equal("Test Paribahan", owner.OrganizationName);
            Assert.Equal(TransportOwnerStatus.Pending, owner.VerificationStatus);
            Assert.DoesNotContain(nid, owner.NidNumberEncrypted);
            Assert.Equal(nid, scope.ServiceProvider.GetRequiredService<SensitiveDataProtector>().Decrypt(owner.NidNumberEncrypted));
            Assert.Equal(3, owner.Documents.Count);
            Assert.Single(owner.History);
            Assert.Equal(UserRoles.BusOwner, (await db.Users.AsNoTracking().SingleAsync(u => u.Id == userId)).Role);
        }

        // The ordinary login works, but only through the bus owner role.
        var email = (string)sent["email"]!;
        var login = await Visitor().PostAsJsonAsync("/auth/login", new { email, password = "Owner2026", role = "bus_owner" });
        Assert.True(login.StatusCode == HttpStatusCode.OK, await login.Content.ReadAsStringAsync());
        Assert.Equal(HttpStatusCode.Forbidden, (await Visitor().PostAsJsonAsync("/auth/login", new { email, password = "Owner2026", role = "commuter" })).StatusCode);

        // A pending owner sees their status but is kept out of the owner area; the NID never comes back.
        var status = await (await client.GetAsync("/api/bus-owner-registration/status")).Content.ReadAsStringAsync();
        Assert.Contains("PENDING", status);
        Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync("/api/bus-owner/dashboard")).StatusCode);
        var mine = await (await client.GetAsync("/api/bus-owner-registration/my-application")).Content.ReadAsStringAsync();
        Assert.DoesNotContain(nid, mine);
        Assert.Contains($"••••••{nid[^4..]}", mine);
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync("/api/bus-owner-registration/documents/trade_license")).StatusCode);
    }

    [SkippableFact]
    public async Task Bad_and_duplicate_applications_are_refused()
    {
        RequireServer();
        var (_, _, first, sent) = await RegisterAsync();

        async Task<HttpStatusCode> Try(Action<Dictionary<string, object?>> change) =>
            (await Visitor().PostAsJsonAsync("/api/bus-owner-registration/register", Application(change))).StatusCode;

        Assert.Equal(HttpStatusCode.Conflict, await Try(b => b["email"] = sent["email"]));
        Assert.Equal(HttpStatusCode.Conflict, await Try(b => b["registrationNumber"] = ((string)sent["registrationNumber"]!).ToLowerInvariant()));
        Assert.Equal(HttpStatusCode.Conflict, await Try(b => b["tradeLicenseNumber"] = sent["tradeLicenseNumber"]));
        Assert.Equal(HttpStatusCode.Conflict, await Try(b => b["nidNumber"] = sent["nidNumber"]));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(b => b["organizationType"] = "Government"));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(b => b["organizationEmail"] = "nope"));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(b => b["representativePhone"] = "123"));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(b => b["password"] = "short"));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(b => b["documents"] = new Dictionary<string, string> { ["trade_license"] = Png, ["registration_certificate"] = Png }));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(b => b["acceptTerms"] = false));
        // The quick commuter sign-up cannot make a bus owner.
        Assert.Equal(HttpStatusCode.BadRequest, (await Visitor().PostAsJsonAsync("/auth/signup",
            new { name = "Sneaky", email = $"{Guid.NewGuid():N}@x.test", password = "Secret123", role = "bus_owner" })).StatusCode);
        Assert.Equal("PENDING", first.GetProperty("data").GetProperty("verificationStatus").GetString());
    }

    [SkippableFact]
    public async Task Admins_approve_or_reject_and_only_admins_see_applications()
    {
        RequireServer();
        var (approvedId, approvedClient, _, _) = await RegisterAsync();
        var (rejectedId, rejectedClient, _, _) = await RegisterAsync();
        var (_, admin) = await server.CreateAdminAsync();
        var (_, commuter) = await server.CreateUserAsync();

        // Nobody but an admin can list or open applications or their documents.
        Assert.Equal(HttpStatusCode.Forbidden, (await commuter.GetAsync("/api/admin/bus-owners")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await approvedClient.GetAsync($"/api/admin/bus-owners/{rejectedId}")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await approvedClient.GetAsync($"/api/admin/bus-owners/{rejectedId}/documents/trade_license")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await commuter.GetAsync("/api/bus-owner-registration/status")).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Visitor().GetAsync("/api/admin/bus-owners")).StatusCode);

        var details = await JsonOf(await admin.GetAsync($"/api/admin/bus-owners/{approvedId}"));
        Assert.Equal(2, details.GetProperty("data").GetProperty("allowedActions").GetArrayLength());
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/api/admin/bus-owners/{approvedId}/documents/representative_id")).StatusCode);

        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/admin/bus-owners/{approvedId}/approve", new { })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await admin.PutAsJsonAsync($"/api/admin/bus-owners/{approvedId}/reject", new { reason = "Too late now" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await approvedClient.GetAsync("/api/bus-owner/dashboard")).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, (await admin.PutAsJsonAsync($"/api/admin/bus-owners/{rejectedId}/reject", new { reason = "" })).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PutAsJsonAsync($"/api/admin/bus-owners/{rejectedId}/reject", new { reason = "Trade licence photo is unreadable." })).StatusCode);
        var status = await JsonOf(await rejectedClient.GetAsync("/api/bus-owner-registration/status"));
        Assert.Equal("REJECTED", status.GetProperty("data").GetProperty("verificationStatus").GetString());
        Assert.Equal("Trade licence photo is unreadable.", status.GetProperty("data").GetProperty("rejectionReason").GetString());
        Assert.Equal(HttpStatusCode.Forbidden, (await rejectedClient.GetAsync("/api/bus-owner/dashboard")).StatusCode);

        // An owner cannot approve themselves.
        Assert.Equal(HttpStatusCode.Forbidden, (await rejectedClient.PutAsJsonAsync($"/api/admin/bus-owners/{rejectedId}/approve", new { })).StatusCode);
    }
}
