using System.Net;
using Marketplace.IntegrationTests.Support;
using Marketplace.Infrastructure.Persistence;
using Marketplace.Modules.Catalog.DataObjects;
using Marketplace.Modules.Identity.DataObjects;
using Marketplace.Modules.Providers.DataObjects;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace Marketplace.IntegrationTests;

[Collection(ApiCollection.Name)]
public sealed class ProviderAndCatalogTests(MarketplaceApi api)
{
    private const string Organizations = "/v1/provider/organizations";

    private static object NewProvider(string type, string name) => new { typeKey = type, displayName = name, timeZoneId = "America/Chicago" };

    [Fact]
    public async Task Providers_with_the_same_name_get_unique_slugs()
    {
        var name = $"Twin Name {Guid.NewGuid():N}"[..20];
        var first = await (await api.NewUser(out _).PostJsonAsync(Organizations, NewProvider("organization", name))).ReadJsonAsync();
        var second = await (await api.NewUser(out _).PostJsonAsync(Organizations, NewProvider("organization", name))).ReadJsonAsync();
        var firstSlug = first.GetProperty("slug").GetString()!;
        Assert.Equal(firstSlug + "-2", second.GetProperty("slug").GetString());
    }

    [Fact]
    public async Task Creating_a_provider_validates_input()
    {
        var response = await api.NewUser(out _).PostJsonAsync(Organizations, new { typeKey = "franchise", displayName = "", timeZoneId = "Mars/Olympus" });
        var errors = (await response.ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors");
        Assert.True(errors.TryGetProperty("typeKey", out _));
        Assert.True(errors.TryGetProperty("displayName", out _));
        Assert.True(errors.TryGetProperty("timeZoneId", out _));
    }

    [Fact]
    public async Task Stale_update_is_rejected_with_409()
    {
        var owner = api.NewUser(out _);
        var workspace = await (await owner.PostJsonAsync(Organizations, NewProvider("organization", "Version Check Co"))).ReadJsonAsync();
        var url = $"{Organizations}/{workspace.GetProperty("id").GetGuid()}";
        var staleVersion = workspace.GetProperty("rowVersion").GetString();

        var first = await owner.PutJsonAsync(url, new { displayName = "Version Check One", about = "Updated", timeZoneId = "America/Chicago", rowVersion = staleVersion });
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.NotEqual(staleVersion, (await first.ReadJsonAsync()).GetProperty("rowVersion").GetString());

        var second = await owner.PutJsonAsync(url, new { displayName = "Version Check Two", timeZoneId = "America/Chicago", rowVersion = staleVersion });
        await second.ShouldBeProblemAsync(409, "resource.stale_version");
        Assert.Equal("Version Check One", (await owner.GetJsonAsync(url)).GetProperty("displayName").GetString());
    }

    [Fact]
    public async Task Organization_can_add_and_remove_staff_but_keeps_an_owner()
    {
        var owner = api.NewUser(out _);
        var workspace = await (await owner.PostJsonAsync(Organizations, NewProvider("organization", "Team Co"))).ReadJsonAsync();
        var members = $"{Organizations}/{workspace.GetProperty("id").GetGuid()}/members";

        var colleague = api.NewUser(out var colleagueEmail);
        var colleagueId = (await colleague.GetJsonAsync("/v1/me")).GetProperty("id").GetGuid();

        var added = await owner.PostJsonAsync(members, new { email = colleagueEmail.ToUpperInvariant(), role = "Staff" });
        Assert.Equal(HttpStatusCode.Created, added.StatusCode);
        await (await owner.PostJsonAsync(members, new { email = colleagueEmail, role = "Staff" })).ShouldBeProblemAsync(409, "resource.conflict");
        Assert.Equal(2, (await owner.GetJsonAsync(members)).GetArrayLength());

        // The new staff member now sees the workspace, with staff rights only.
        Assert.Equal("Staff", (await colleague.GetJsonAsync(members[..^"/members".Length])).GetProperty("myRole").GetString());
        await (await colleague.GetAsync(members)).ShouldBeProblemAsync(403, "auth.forbidden");

        var ownerId = (await owner.GetJsonAsync("/v1/me")).GetProperty("id").GetGuid();
        await (await owner.DeleteAsync($"{members}/{ownerId}")).ShouldBeProblemAsync(409, "resource.conflict");
        Assert.Equal(HttpStatusCode.NoContent, (await owner.DeleteAsync($"{members}/{colleagueId}")).StatusCode);
        await (await colleague.GetAsync(members[..^"/members".Length])).ShouldBeProblemAsync(403, "auth.forbidden");
    }

    [Fact]
    public async Task Individual_provider_cannot_add_members()
    {
        var owner = api.NewUser(out _);
        var workspace = await (await owner.PostJsonAsync(Organizations, NewProvider("individual", "Solo Pro"))).ReadJsonAsync();
        await api.NewUser(out var otherEmail).GetJsonAsync("/v1/me");

        var response = await owner.PostJsonAsync($"{Organizations}/{workspace.GetProperty("id").GetGuid()}/members", new { email = otherEmail, role = "Staff" });
        await response.ShouldBeProblemAsync(409, "resource.conflict");
    }

    [Fact]
    public async Task Categories_are_public_and_carry_their_schema()
    {
        var categories = await api.Anonymous().GetJsonAsync("/v1/categories");
        var statuses = categories.EnumerateArray().ToDictionary(c => c.GetProperty("slug").GetString()!, c => c.GetProperty("status").GetString());
        Assert.Equal("Active", statuses["residential-cleaning"]);
        Assert.Equal("Active", statuses["mobile-car-detailing"]);
        Assert.Equal("ComingSoon", statuses["handyman"]);

        var cleaning = await api.Anonymous().GetJsonAsync("/v1/categories/residential-cleaning");
        var schema = cleaning.GetProperty("currentSchema");
        Assert.Equal("calculated", schema.GetProperty("pricingModelKey").GetString());
        var keys = schema.GetProperty("inputSchema").GetProperty("fields").EnumerateArray().Select(f => f.GetProperty("key").GetString());
        Assert.Equal(["bedrooms", "bathrooms", "cleaningType", "frequency"], keys);
    }

    [Fact]
    public async Task Admin_adds_a_new_category_and_versions_its_schema_without_code_changes()
    {
        var admin = await api.SignInAsync("admin");
        var slug = $"lawn-care-{Guid.NewGuid():N}"[..24];
        var created = await admin.PostJsonAsync("/v1/admin/categories",
            new { name = "Lawn care", slug, description = "Mowing and edging.", status = "Hidden", synonyms = new[] { "Mowing" }, sortOrder = 90 });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var categoryId = (await created.ReadJsonAsync()).GetProperty("id").GetGuid();

        // Hidden categories are invisible to the public but visible to staff.
        await (await api.Anonymous().GetAsync($"/v1/categories/{slug}")).ShouldBeProblemAsync(404, "resource.not_found");
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync($"/v1/categories/{slug}")).StatusCode);

        object Schema(int max) => new
        {
            pricingModelKey = "hourly",
            inputSchema = new { fields = new object[] { new { key = "lawnSize", label = "Lawn size (sq ft)", type = "integer", required = true, min = 100, max } } },
        };
        var v1 = await (await admin.PostJsonAsync($"/v1/admin/categories/{categoryId}/schemas", Schema(10000))).ReadJsonAsync();
        var v2 = await (await admin.PostJsonAsync($"/v1/admin/categories/{categoryId}/schemas", Schema(20000))).ReadJsonAsync();
        Assert.Equal(1, v1.GetProperty("version").GetInt32());
        Assert.Equal(2, v2.GetProperty("version").GetInt32());

        var details = await admin.GetJsonAsync($"/v1/categories/{slug}");
        Assert.Equal(2, details.GetProperty("currentSchema").GetProperty("version").GetInt32());
        Assert.Equal("mowing", details.GetProperty("category").GetProperty("synonyms")[0].GetString());

        await (await admin.PostJsonAsync("/v1/admin/categories", new { name = "Lawn care", slug, status = "Hidden" }))
            .ShouldBeProblemAsync(409, "resource.conflict");
    }

    [Fact]
    public async Task Invalid_schema_is_rejected_with_field_errors()
    {
        var admin = await api.SignInAsync("admin");
        var cleaning = await admin.GetJsonAsync("/v1/categories/residential-cleaning");
        var categoryId = cleaning.GetProperty("category").GetProperty("id").GetGuid();

        var response = await admin.PostJsonAsync($"/v1/admin/categories/{categoryId}/schemas", new
        {
            pricingModelKey = "barter",
            inputSchema = new { fields = new object[] { new { key = "Bad Key", label = "", type = "colour" } } },
        });
        var errors = (await response.ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors");
        Assert.True(errors.TryGetProperty("pricingModelKey", out _));
        Assert.True(errors.TryGetProperty("inputSchema.fields[0].key", out _));
        Assert.True(errors.TryGetProperty("inputSchema.fields[0].type", out _));
        Assert.Equal(1, (await admin.GetJsonAsync("/v1/categories/residential-cleaning")).GetProperty("currentSchema").GetProperty("version").GetInt32());
    }

    [Theory]
    [InlineData("support")]
    [InlineData("sparkle-owner")]
    public async Task Only_admins_configure_the_catalog(string persona)
    {
        var client = await api.SignInAsync(persona);
        var response = await client.PostJsonAsync("/v1/admin/categories", new { name = "Nope", status = "Hidden" });
        await response.ShouldBeProblemAsync(403, "auth.forbidden");
    }

    [Fact]
    public async Task Seeding_twice_does_not_duplicate_data()
    {
        async Task<(int, int, int, int, int, int)> Counts() => await api.AsActorAsync(a => a.BecomeSystem(), async db => (
            await db.Set<User>().CountAsync(u => u.Email.EndsWith("@sandbox.example")),
            await db.Set<Account>().CountAsync(a => a.Email!.EndsWith("@sandbox.example")),
            await db.Set<Provider>().CountAsync(p => p.Slug == "sparkle-and-shine-cleaning" || p.Slug == "lone-star-mobile-detailing" || p.Slug == "marias-home-cleaning"),
            await db.Set<PricingModel>().CountAsync(),
            await db.Set<ProviderTypeDefinition>().CountAsync(),
            await db.Set<ServiceSchema>().CountAsync(s => s.Version == 1 && s.PublishedByUserId == null)));

        var before = await Counts();
        await api.Services.GetRequiredService<DatabaseInitializer>().SeedAsync(includeDemoData: true);
        Assert.Equal(before, await Counts());
        Assert.Equal((7, 7, 3, 5, 2, 2), before);
    }

    [Fact]
    public async Task Readiness_reports_the_database()
    {
        Assert.Equal(HttpStatusCode.OK, (await api.Anonymous().GetAsync("/health/ready")).StatusCode);
    }
}
