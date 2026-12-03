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

// The rules a bus must pass, without a database.
public class OwnerBusRuleTests
{
    private static OwnerBusRequest Valid() => new()
    {
        RegistrationNumber = " Dhaka  Metro-Ba 11-1234 ", Model = "Hino AK1J", Capacity = 40, BusType = "non-ac", Status = "active", ManufacturingYear = 2020,
    };

    [Fact]
    public void A_complete_bus_is_cleaned()
    {
        var (bus, problem) = OwnerBusRules.Check(Valid(), 2026);
        Assert.Null(problem);
        Assert.Equal("Dhaka Metro-Ba 11-1234", bus!.RegistrationNumber);
        Assert.Equal("DHAKAMETROBA111234", bus.RegistrationKey);
        Assert.Equal("Non-AC", bus.BusType);
        Assert.Equal("ACTIVE", bus.Status);
    }

    [Fact]
    public void Bangla_digits_count_as_ordinary_digits()
    {
        Assert.Equal(OwnerBusRules.RegistrationKey("ঢাকা মেট্রো-ব 11-1234"), OwnerBusRules.RegistrationKey("ঢাকা মেট্রো ব ১১১২৩৪"));
        Assert.Null(OwnerBusRules.Check(new OwnerBusRequest { RegistrationNumber = "ঢাকা মেট্রো-ব ১১-১২৩৪", Model = "Hino", Capacity = 1, BusType = "AC", Status = "ACTIVE" }, 2026).Problem);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(0)]
    [InlineData(-5)]
    [InlineData(151)]
    public void Capacity_must_be_a_positive_number_of_seats(int? capacity)
    {
        var bus = Valid();
        bus.Capacity = capacity;
        Assert.Contains("Capacity", OwnerBusRules.Check(bus, 2026).Problem);
    }

    [Fact]
    public void Missing_or_wrong_fields_are_refused()
    {
        void Refused(Action<OwnerBusRequest> change)
        {
            var bus = Valid();
            change(bus);
            Assert.NotNull(OwnerBusRules.Check(bus, 2026).Problem);
        }
        Refused(b => b.RegistrationNumber = " ");
        Refused(b => b.RegistrationNumber = "Dhaka Metro");
        Refused(b => b.RegistrationNumber = "<b>11-1234</b>");
        Refused(b => b.Model = "");
        Refused(b => b.BusType = "Sleeper");
        Refused(b => b.Status = "SOLD");
        Refused(b => b.ManufacturingYear = 1900);
        Refused(b => b.ManufacturingYear = 2030);
        Refused(b => b.Description = new string('x', 1001));
    }

    [Fact]
    public void Files_must_be_real_images_of_a_known_type()
    {
        const string fake = "data:image/png;base64,PHNjcmlwdD4=";
        Assert.NotNull(OwnerBusRules.CheckImage(fake, true, 1000).Problem);
        Assert.NotNull(OwnerBusRules.CheckImage(null, true, 1000).Problem);
        Assert.Null(OwnerBusRules.CheckImage(null, false, 1000).Problem);
        Assert.NotNull(OwnerBusRules.CheckDocuments(new() { ["registration_certificate"] = fake }, [], 1000).Problem);
        Assert.NotNull(OwnerBusRules.CheckDocuments(new() { ["passport"] = fake }, [], 1000).Problem);
        Assert.Contains("registration certificate", OwnerBusRules.CheckDocuments(null, OwnerBusDocumentTypes.Required, 1000).Problem);
    }
}

// Bus management end to end against PostgreSQL (skipped without SMARTCOMMUTE_TEST_DB).
[Collection(ServerCollection.Name)]
public class OwnerBusFlowTests(TestServerFixture server)
{
    private const string Url = "/api/bus-owner/buses";
    private const string Png = "data:image/png;base64,iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAQAAAC1HAwCAAAAC0lEQVR42mNkYAAAAAYAAjCB0C8AAAAASUVORK5CYII=";
    private static readonly string Jpeg = "data:image/jpeg;base64," + Convert.ToBase64String([0xFF, 0xD8, 0xFF, 0xE0, 1, 2, 3, 4, 5, 6, 7, 8, 9, 10, 11, 12]);

    private void RequireServer() => Skip.If(server.Factory is null, server.SkipReason);

    private static async Task<JsonElement> JsonOf(HttpResponseMessage response) => JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement;

    private static string Plate() => $"Dhaka Metro-Ba {Random.Shared.Next(10, 99)}-{Guid.NewGuid().ToString("N")[..12]}1";

    private async Task<(Guid OwnerId, HttpClient Client)> OwnerAsync(string status = TransportOwnerStatus.Approved)
    {
        await using var scope = server.Scope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var tokens = scope.ServiceProvider.GetRequiredService<JwtTokenService>();
        var id = Guid.NewGuid().ToString("N");
        var user = new User { Name = "Owner", Email = $"{id}@owner.test", FriendCode = id[..5].ToUpperInvariant(), PasswordHash = "x", Role = UserRoles.BusOwner };
        var owner = new TransportOwner
        {
            User = user, OrganizationName = "Test Paribahan", OrganizationType = TransportOrganizationTypes.Individual, OfficeAddress = "Gulshan",
            NidNumberHash = id, NidNumberEncrypted = "x", VerificationStatus = status,
        };
        var session = new UserSession { User = user, CreatedAt = DateTime.UtcNow, ExpiresAt = tokens.NewExpiry() };
        db.AddRange(user, owner, session);
        await db.SaveChangesAsync();
        return (owner.Id, server.ClientFor(tokens.CreateToken(user, session)));
    }

    private static Dictionary<string, object?> Bus(Action<Dictionary<string, object?>>? change = null)
    {
        var body = new Dictionary<string, object?>
        {
            ["registrationNumber"] = Plate(), ["model"] = "Hino AK1J", ["capacity"] = 40, ["busType"] = "AC", ["status"] = "ACTIVE",
            ["manufacturingYear"] = 2021, ["description"] = "City service", ["image"] = Png,
            ["documents"] = new Dictionary<string, string> { ["registration_certificate"] = Png },
            // The server must ignore an owner sent by the client.
            ["transportOwnerId"] = Guid.NewGuid(), ["ownerId"] = Guid.NewGuid(),
        };
        change?.Invoke(body);
        return body;
    }

    private static async Task<JsonElement> AddAsync(HttpClient client, Action<Dictionary<string, object?>>? change = null)
    {
        var response = await client.PostAsJsonAsync(Url, Bus(change));
        var json = await JsonOf(response);
        Assert.True(response.StatusCode == HttpStatusCode.Created, json.ToString());
        return json.GetProperty("data");
    }

    [SkippableFact]
    public async Task An_owner_adds_views_searches_updates_and_deletes_a_bus()
    {
        RequireServer();
        var (ownerId, client) = await OwnerAsync();
        var plate = Plate();
        var added = await AddAsync(client, b => b["registrationNumber"] = plate);
        await AddAsync(client, b => b["status"] = "INACTIVE");
        var id = added.GetProperty("id").GetGuid();

        await using (var scope = server.Scope())
        {
            Assert.Equal(ownerId, (await scope.ServiceProvider.GetRequiredService<AppDbContext>().OwnerBuses.AsNoTracking().SingleAsync(b => b.Id == id)).TransportOwnerId);
        }

        var list = await JsonOf(await client.GetAsync(Url));
        Assert.Equal(2, list.GetProperty("total").GetInt32());
        Assert.Equal(1, list.GetProperty("stats").GetProperty("inactive").GetInt32());
        // Found in any spelling of the plate.
        var found = await JsonOf(await client.GetAsync($"{Url}?search={Uri.EscapeDataString(plate.Replace("-", " ").ToLowerInvariant())}"));
        Assert.Equal(id, Assert.Single(found.GetProperty("data").EnumerateArray()).GetProperty("id").GetGuid());

        var image = await client.GetAsync(added.GetProperty("imageUrl").GetString());
        Assert.Equal("image/png", image.Content.Headers.ContentType!.MediaType);
        Assert.True(image.Headers.CacheControl!.NoStore);

        // Details, photo and papers change together; the replaced photo gets a new address.
        var update = await client.PutAsJsonAsync($"{Url}/{id}", Bus(b =>
        {
            b["registrationNumber"] = plate; b["model"] = "Ashok Leyland"; b["capacity"] = 52; b["busType"] = "Non-AC"; b["status"] = "INACTIVE"; b["image"] = Jpeg;
            b["documents"] = new Dictionary<string, string> { ["route_permit"] = Png };
        }));
        var updated = (await JsonOf(update)).GetProperty("data");
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.Equal(52, updated.GetProperty("capacity").GetInt32());
        Assert.Equal(2, updated.GetProperty("documents").GetArrayLength());
        Assert.NotEqual(added.GetProperty("imageUrl").GetString(), updated.GetProperty("imageUrl").GetString());
        Assert.Equal("image/jpeg", (await client.GetAsync(updated.GetProperty("imageUrl").GetString())).Content.Headers.ContentType!.MediaType);

        // Without new files the stored ones stay; an optional paper can be removed, the certificate cannot.
        Dictionary<string, object?> Edit(params string[] removed) => Bus(b => { b["registrationNumber"] = plate; b["image"] = null; b["documents"] = null; b["removedDocuments"] = removed; });
        Assert.Equal(HttpStatusCode.BadRequest, (await client.PutAsJsonAsync($"{Url}/{id}", Edit("registration_certificate"))).StatusCode);
        var kept = await client.PutAsJsonAsync($"{Url}/{id}", Edit("route_permit"));
        Assert.Equal(HttpStatusCode.OK, kept.StatusCode);
        var details = (await JsonOf(await client.GetAsync($"{Url}/{id}"))).GetProperty("data");
        Assert.Equal(1, details.GetProperty("documents").GetArrayLength());
        Assert.Equal(updated.GetProperty("imageUrl").GetString(), details.GetProperty("imageUrl").GetString());
        Assert.Equal(HttpStatusCode.OK, (await client.GetAsync($"{Url}/{id}/documents/registration_certificate")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Url}/{id}/documents/route_permit")).StatusCode);

        // Deleted: gone for the owner, kept in the database, and the plate can be registered again.
        Assert.Equal(HttpStatusCode.OK, (await client.DeleteAsync($"{Url}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Url}/{id}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.GetAsync($"{Url}/{id}/image")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await client.DeleteAsync($"{Url}/{id}")).StatusCode);
        await using (var scope = server.Scope())
        {
            Assert.NotNull((await scope.ServiceProvider.GetRequiredService<AppDbContext>().OwnerBuses.AsNoTracking().SingleAsync(b => b.Id == id)).DeletedAt);
        }
        await AddAsync(client, b => b["registrationNumber"] = plate);
    }

    [SkippableFact]
    public async Task Duplicate_numbers_and_bad_details_are_refused()
    {
        RequireServer();
        var (_, client) = await OwnerAsync();
        var (_, other) = await OwnerAsync();
        var plate = Plate();
        await AddAsync(client, b => b["registrationNumber"] = plate);
        var second = await AddAsync(client);

        async Task<HttpStatusCode> Try(HttpClient c, Action<Dictionary<string, object?>> change) => (await c.PostAsJsonAsync(Url, Bus(change))).StatusCode;
        Assert.Equal(HttpStatusCode.Conflict, await Try(client, b => b["registrationNumber"] = plate));
        Assert.Equal(HttpStatusCode.Conflict, await Try(other, b => b["registrationNumber"] = plate.Replace("-", "").ToUpperInvariant()));
        Assert.Equal(HttpStatusCode.Conflict, (await client.PutAsJsonAsync($"{Url}/{second.GetProperty("id").GetGuid()}", Bus(b => b["registrationNumber"] = plate))).StatusCode);

        Assert.Equal(HttpStatusCode.BadRequest, await Try(client, b => b["capacity"] = 0));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(client, b => b["capacity"] = -3));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(client, b => b["capacity"] = "forty"));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(client, b => b["model"] = ""));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(client, b => b["image"] = null));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(client, b => b["image"] = "data:image/png;base64,PHNjcmlwdD4="));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(client, b => b["documents"] = null));
        Assert.Equal(HttpStatusCode.BadRequest, await Try(client, b => b["documents"] = new Dictionary<string, string> { ["registration_certificate"] = "data:application/pdf;base64,JVBERi0=" }));
    }

    [SkippableFact]
    public async Task Two_requests_for_the_same_number_at_once_make_one_bus()
    {
        RequireServer();
        var (_, client) = await OwnerAsync();
        var plate = Plate();
        var responses = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => client.PostAsJsonAsync(Url, Bus(b => b["registrationNumber"] = plate))));
        Assert.Single(responses, r => r.StatusCode == HttpStatusCode.Created);
        Assert.Equal(4, responses.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [SkippableFact]
    public async Task Only_verified_bus_owners_get_in()
    {
        RequireServer();
        var (_, commuter) = await server.CreateUserAsync();
        var (_, admin) = await server.CreateAdminAsync();
        var (_, pending) = await OwnerAsync(TransportOwnerStatus.Pending);
        var (_, rejected) = await OwnerAsync(TransportOwnerStatus.Rejected);

        Assert.Equal(HttpStatusCode.Unauthorized, (await server.ClientFor(null).GetAsync(Url)).StatusCode);
        foreach (var client in new[] { commuter, admin, pending, rejected })
        {
            Assert.Equal(HttpStatusCode.Forbidden, (await client.GetAsync(Url)).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.PostAsJsonAsync(Url, Bus())).StatusCode);
            Assert.Equal(HttpStatusCode.Forbidden, (await client.DeleteAsync($"{Url}/{Guid.NewGuid()}")).StatusCode);
        }
    }

    [SkippableFact]
    public async Task An_owner_cannot_reach_another_owners_bus()
    {
        RequireServer();
        var (_, client) = await OwnerAsync();
        var (_, other) = await OwnerAsync();
        var bus = await AddAsync(client);
        var url = $"{Url}/{bus.GetProperty("id").GetGuid()}";

        Assert.Equal(0, (await JsonOf(await other.GetAsync(Url))).GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"{url}/image")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.GetAsync($"{url}/documents/registration_certificate")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.PutAsJsonAsync(url, Bus())).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await other.DeleteAsync(url)).StatusCode);
        Assert.Equal(bus.GetProperty("registrationNumber").GetString(),
            (await JsonOf(await client.GetAsync(url))).GetProperty("data").GetProperty("registrationNumber").GetString());
    }
}
