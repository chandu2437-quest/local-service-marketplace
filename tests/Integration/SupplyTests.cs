using System.Net;
using System.Text.Json;
using Marketplace.IntegrationTests.Support;
using Marketplace.Infrastructure.Persistence.DataObjects;
using Marketplace.Modules.Catalog.DataObjects;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Seeding;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.IntegrationTests;

/// <summary>Sprint 2 acceptance: a provider onboards, is verified by an admin and appears publicly with its services.</summary>
[Collection(ApiCollection.Name)]
public sealed class SupplyTests(MarketplaceApi api)
{
    private const string Organizations = "/v1/provider/organizations";
    private static readonly Guid Sparkle = DemoIds.Providers.SparkleCleaning;

    private static object CleaningRules(long basePrice = 6000) => new
    {
        currency = "USD",
        baseAmount = basePrice,
        adjustments = new object[]
        {
            new { field = "bedrooms", kind = "perUnit", amount = 1000 },
            new { field = "bathrooms", kind = "perUnit", amount = 1500 },
            new { field = "cleaningType", kind = "option", optionAmounts = new { deep = 4000 } },
        },
        addOns = new object[] { new { key = "windows", label = "Inside windows", amount = 3000 } },
    };

    private async Task<Guid> CategoryIdAsync(string slug) =>
        (await api.Anonymous().GetJsonAsync($"/v1/categories/{slug}")).GetProperty("category").GetProperty("id").GetGuid();

    private async Task<int> ActiveProviderCountAsync(string slug) =>
        (await api.Anonymous().GetJsonAsync("/v1/categories")).EnumerateArray()
        .Single(c => c.GetProperty("slug").GetString() == slug).GetProperty("activeProviderCount").GetInt32();

    private async Task<(HttpClient Owner, Guid ProviderId, string Slug)> NewProviderAsync(string type = "organization")
    {
        var owner = api.NewUser(out _);
        var created = await (await owner.PostJsonAsync(Organizations,
            new { typeKey = type, displayName = $"Fresh Start {Guid.NewGuid():N}"[..24], timeZoneId = "America/Chicago" })).ReadJsonAsync();
        return (owner, created.GetProperty("id").GetGuid(), created.GetProperty("slug").GetString()!);
    }

    private async Task<JsonElement> CreateServiceAsync(HttpClient owner, Guid providerId, bool publish = true, object? rules = null)
    {
        var response = await owner.PostJsonAsync($"{Organizations}/{providerId}/services", new
        {
            categoryId = await CategoryIdAsync("residential-cleaning"), name = "Standard clean",
            description = "Kitchens, bathrooms and floors.", durationMinutes = 120, priceRules = rules ?? CleaningRules(),
        });
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var service = await response.ReadJsonAsync();
        if (!publish) return service;
        var published = await owner.PostAsync($"/v1/provider/services/{service.GetProperty("summary").GetProperty("id").GetGuid()}/publish", null);
        return await published.ReadJsonAsync();
    }

    /// <summary>Completes every onboarding step and submits for review.</summary>
    private async Task<(HttpClient Owner, Guid ProviderId, string Slug)> SubmittedProviderAsync()
    {
        var (owner, providerId, slug) = await NewProviderAsync();
        var workspace = await owner.GetJsonAsync($"{Organizations}/{providerId}");
        (await owner.PutJsonAsync($"{Organizations}/{providerId}", new
        {
            displayName = workspace.GetProperty("displayName").GetString(), about = "A fictional cleaning business for tests.",
            timeZoneId = "America/Chicago", rowVersion = workspace.GetProperty("rowVersion").GetString(),
        })).EnsureSuccessStatusCode();
        (await owner.PutJsonAsync($"{Organizations}/{providerId}/service-area", new { postalCode = "75039", serviceRadiusKm = 15 })).EnsureSuccessStatusCode();
        (await owner.PutJsonAsync($"{Organizations}/{providerId}/verification",
            new { legalName = "Fresh Start LLC (fictional)", licenseNumber = "TX-000", insuranceReference = "POL-000" })).EnsureSuccessStatusCode();
        await CreateServiceAsync(owner, providerId);
        (await owner.PostAsync($"{Organizations}/{providerId}/submit", null)).EnsureSuccessStatusCode();
        return (owner, providerId, slug);
    }

    private async Task ApproveAsync(Guid providerId) =>
        (await (await api.SignInAsync("admin")).PostJsonAsync($"/v1/admin/providers/{providerId}/review",
            new { decision = "Approve", reason = "Documents checked." })).EnsureSuccessStatusCode();

    // ---- The acceptance journey ------------------------------------------------------------

    [Fact]
    public async Task Provider_onboards_is_verified_and_becomes_publicly_listed()
    {
        var before = await ActiveProviderCountAsync("residential-cleaning");
        var (owner, providerId, slug) = await NewProviderAsync();

        // A new business starts with every step open and cannot be submitted.
        var onboarding = await owner.GetJsonAsync($"{Organizations}/{providerId}/onboarding");
        Assert.Equal(["profile", "serviceArea", "verification", "services"], onboarding.GetProperty("steps").EnumerateArray().Select(s => s.GetProperty("key").GetString()));
        Assert.All(onboarding.GetProperty("steps").EnumerateArray(), step => Assert.False(step.GetProperty("done").GetBoolean()));
        var early = await (await owner.PostAsync($"{Organizations}/{providerId}/submit", null)).ShouldBeProblemAsync(409, "provider.onboarding_incomplete");
        Assert.Equal(4, early.GetProperty("errors").EnumerateObject().Count());

        var workspace = await owner.GetJsonAsync($"{Organizations}/{providerId}");
        await owner.PutJsonAsync($"{Organizations}/{providerId}", new
        {
            displayName = workspace.GetProperty("displayName").GetString(), about = "Friendly fictional cleaners.",
            timeZoneId = "America/Chicago", rowVersion = workspace.GetProperty("rowVersion").GetString(),
        });
        var area = await (await owner.PutJsonAsync($"{Organizations}/{providerId}/service-area", new { postalCode = "75062", serviceRadiusKm = 10 })).ReadJsonAsync();
        Assert.Equal("Irving", area.GetProperty("serviceArea").GetProperty("city").GetString());
        await owner.PutJsonAsync($"{Organizations}/{providerId}/verification", new { legalName = "Fresh Start LLC (fictional)" });

        // A draft service does not complete the step; a published one does.
        var draft = await CreateServiceAsync(owner, providerId, publish: false);
        Assert.False((await owner.GetJsonAsync($"{Organizations}/{providerId}/onboarding")).GetProperty("isComplete").GetBoolean());
        await owner.PostAsync($"/v1/provider/services/{draft.GetProperty("summary").GetProperty("id").GetGuid()}/publish", null);

        var ready = await owner.GetJsonAsync($"{Organizations}/{providerId}/onboarding");
        Assert.True(ready.GetProperty("canSubmit").GetBoolean());
        var submitted = await (await owner.PostAsync($"{Organizations}/{providerId}/submit", null)).ReadJsonAsync();
        Assert.Equal("PendingReview", submitted.GetProperty("status").GetString());
        Assert.Equal("Pending", submitted.GetProperty("verificationStatus").GetString());
        await (await owner.PostAsync($"{Organizations}/{providerId}/submit", null)).ShouldBeProblemAsync(409, "resource.conflict");

        // Not public until an administrator approves, with a recorded reason.
        await (await api.Anonymous().GetAsync($"/v1/providers/{slug}")).ShouldBeProblemAsync(404, "resource.not_found");
        var admin = await api.SignInAsync("admin");
        var queue = await admin.GetJsonAsync($"/v1/admin/providers?status=PendingReview&search={slug}");
        Assert.Equal(providerId, Assert.Single(queue.EnumerateArray()).GetProperty("id").GetGuid());
        Assert.Equal(0, (await admin.GetJsonAsync($"/v1/admin/providers?status=Active&search={slug}")).GetArrayLength());
        Assert.Equal("USD", (await api.Anonymous().GetJsonAsync("/v1/categories/residential-cleaning")).GetProperty("currency").GetString());
        Assert.Equal("Fresh Start LLC (fictional)",
            (await admin.GetJsonAsync($"/v1/admin/providers/{providerId}")).GetProperty("verification").GetProperty("legalName").GetString());

        await (await (await api.SignInAsync("support")).PostJsonAsync($"/v1/admin/providers/{providerId}/review",
            new { decision = "Approve", reason = "Looks fine." })).ShouldBeProblemAsync(403, "auth.forbidden");
        var denied = await (await api.SignInAsync("support")).PostJsonAsync($"/v1/admin/providers/{providerId}/suspend", new { reason = "x" });
        Assert.Equal("You do not have permission to do this.", (await denied.ReadJsonAsync()).GetProperty("detail").GetString());
        await (await admin.PostJsonAsync($"/v1/admin/providers/{providerId}/review", new { decision = "Approve" })).ShouldBeProblemAsync(422, "request.invalid");
        var approved = await (await admin.PostJsonAsync($"/v1/admin/providers/{providerId}/review",
            new { decision = "Approve", reason = "Licence and insurance checked." })).ReadJsonAsync();
        Assert.Equal("Active", approved.GetProperty("status").GetString());

        // Now a verified, public listing with its menu, and it counts as inventory for its category.
        var profile = await api.Anonymous().GetJsonAsync($"/v1/providers/{slug}");
        Assert.True(profile.GetProperty("isVerified").GetBoolean());
        var menu = await api.Anonymous().GetJsonAsync($"/v1/providers/{slug}/services");
        var service = Assert.Single(menu.EnumerateArray());
        Assert.Equal("Standard clean", service.GetProperty("name").GetString());
        Assert.Equal(7500, service.GetProperty("startingAmount").GetInt64()); // 60 + 0 bedrooms + 1 bathroom x 15
        Assert.Equal(before + 1, await ActiveProviderCountAsync("residential-cleaning"));

        var audit = await api.AsActorAsync(a => a.BecomeSystem(), db => db.Set<AuditEntry>()
            .SingleAsync(e => e.Action == "provider.approved" && e.EntityId == providerId.ToString()));
        Assert.Equal(DemoIds.Users.Admin, audit.ActorUserId);
        Assert.Equal("Licence and insurance checked.", audit.Reason);
    }

    [Fact]
    public async Task Rejected_provider_sees_the_reason_and_can_fix_and_resubmit()
    {
        var (owner, providerId, slug) = await SubmittedProviderAsync();
        // While under review the verification details are frozen.
        await (await owner.PutJsonAsync($"{Organizations}/{providerId}/verification", new { legalName = "Changed" })).ShouldBeProblemAsync(409, "resource.conflict");

        var admin = await api.SignInAsync("admin");
        var rejected = await (await admin.PostJsonAsync($"/v1/admin/providers/{providerId}/review",
            new { decision = "Reject", reason = "Licence number could not be confirmed." })).ReadJsonAsync();
        Assert.Equal("Draft", rejected.GetProperty("status").GetString());

        var onboarding = await owner.GetJsonAsync($"{Organizations}/{providerId}/onboarding");
        Assert.Equal("Rejected", onboarding.GetProperty("verificationStatus").GetString());
        Assert.Equal("Licence number could not be confirmed.", onboarding.GetProperty("reviewReason").GetString());
        await (await api.Anonymous().GetAsync($"/v1/providers/{slug}")).ShouldBeProblemAsync(404, "resource.not_found");
        await (await admin.PostJsonAsync($"/v1/admin/providers/{providerId}/review", new { decision = "Approve", reason = "Again" }))
            .ShouldBeProblemAsync(409, "resource.conflict");

        (await owner.PutJsonAsync($"{Organizations}/{providerId}/verification", new { legalName = "Fresh Start LLC (fictional)", licenseNumber = "TX-123" })).EnsureSuccessStatusCode();
        var resubmitted = await (await owner.PostAsync($"{Organizations}/{providerId}/submit", null)).ReadJsonAsync();
        Assert.Equal("PendingReview", resubmitted.GetProperty("status").GetString());
    }

    [Fact]
    public async Task Suspending_hides_a_listing_without_deleting_anything()
    {
        var (owner, providerId, slug) = await SubmittedProviderAsync();
        await ApproveAsync(providerId);
        var admin = await api.SignInAsync("admin");

        await (await admin.PostJsonAsync($"/v1/admin/providers/{providerId}/suspend", new { reason = "" })).ShouldBeProblemAsync(422, "request.invalid");
        var suspended = await (await admin.PostJsonAsync($"/v1/admin/providers/{providerId}/suspend", new { reason = "Safety complaint under review." })).ReadJsonAsync();
        Assert.Equal("Suspended", suspended.GetProperty("status").GetString());
        await (await api.Anonymous().GetAsync($"/v1/providers/{slug}")).ShouldBeProblemAsync(404, "resource.not_found");
        await (await api.Anonymous().GetAsync($"/v1/providers/{slug}/services")).ShouldBeProblemAsync(404, "resource.not_found");

        // The owner still has the business and its services.
        Assert.Equal("Suspended", (await owner.GetJsonAsync($"{Organizations}/{providerId}")).GetProperty("status").GetString());
        Assert.Equal(1, (await owner.GetJsonAsync($"{Organizations}/{providerId}/services")).GetArrayLength());

        await (await admin.PostJsonAsync($"/v1/admin/providers/{providerId}/suspend", new { reason = "Twice" })).ShouldBeProblemAsync(409, "resource.conflict");
        (await admin.PostJsonAsync($"/v1/admin/providers/{providerId}/reinstate", new { reason = "Complaint resolved." })).EnsureSuccessStatusCode();
        Assert.Equal(HttpStatusCode.OK, (await api.Anonymous().GetAsync($"/v1/providers/{slug}")).StatusCode);
    }

    // ---- Service area and storefront address -------------------------------------------------

    [Fact]
    public async Task Service_area_must_be_a_known_zip_code_and_a_sensible_radius()
    {
        var (owner, providerId, _) = await NewProviderAsync();
        var unknownZip = await owner.PutJsonAsync($"{Organizations}/{providerId}/service-area", new { postalCode = "99999", serviceRadiusKm = 10 });
        Assert.True((await unknownZip.ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors").TryGetProperty("postalCode", out _));
        var hugeRadius = await owner.PutJsonAsync($"{Organizations}/{providerId}/service-area", new { postalCode = "75039", serviceRadiusKm = 500 });
        Assert.True((await hugeRadius.ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors").TryGetProperty("serviceRadiusKm", out _));
    }

    [Fact]
    public async Task Changing_the_storefront_address_keeps_old_links_working()
    {
        var (owner, providerId, oldSlug) = await SubmittedProviderAsync();
        await ApproveAsync(providerId);
        var newSlug = $"renamed-{Guid.NewGuid():N}"[..20];

        await (await owner.PutJsonAsync($"{Organizations}/{providerId}/slug", new { slug = "Not A Slug!" })).ShouldBeProblemAsync(422, "request.invalid");
        await (await owner.PutJsonAsync($"{Organizations}/{providerId}/slug", new { slug = "marias-home-cleaning" })).ShouldBeProblemAsync(409, "resource.conflict");
        (await owner.PutJsonAsync($"{Organizations}/{providerId}/slug", new { slug = newSlug })).EnsureSuccessStatusCode();

        // The old address answers with the current profile and menu.
        Assert.Equal(newSlug, (await api.Anonymous().GetJsonAsync($"/v1/providers/{oldSlug}")).GetProperty("slug").GetString());
        Assert.Equal(1, (await api.Anonymous().GetJsonAsync($"/v1/providers/{oldSlug}/services")).GetArrayLength());

        // Nobody else can take the retired address, but the owner can take it back.
        var (other, otherId, _) = await NewProviderAsync();
        await (await other.PutJsonAsync($"{Organizations}/{otherId}/slug", new { slug = oldSlug })).ShouldBeProblemAsync(409, "resource.conflict");
        (await owner.PutJsonAsync($"{Organizations}/{providerId}/slug", new { slug = oldSlug })).EnsureSuccessStatusCode();
        Assert.Equal(oldSlug, (await api.Anonymous().GetJsonAsync($"/v1/providers/{newSlug}")).GetProperty("slug").GetString());
    }

    // ---- Services and pricing ------------------------------------------------------------------

    [Fact]
    public async Task Price_preview_matches_the_blueprint_example_using_the_shared_engine()
    {
        var owner = await api.SignInAsync("sparkle-owner");
        var serviceId = (await owner.GetJsonAsync($"{Organizations}/{Sparkle}/services"))[0].GetProperty("id").GetGuid();
        var inputs = new { bedrooms = 2, bathrooms = 2, cleaningType = "standard", frequency = "once" };

        var price = await (await owner.PostJsonAsync($"/v1/provider/services/{serviceId}/price-preview", new { inputs })).ReadJsonAsync();
        Assert.Equal(11500, price.GetProperty("total").GetInt64());
        Assert.Equal("USD", price.GetProperty("currency").GetString());
        Assert.Equal(["Base price", "Bedrooms", "Bathrooms"], price.GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("label").GetString()));

        var withOven = await (await owner.PostJsonAsync($"/v1/provider/services/{serviceId}/price-preview", new { inputs, addOns = new[] { "oven" } })).ReadJsonAsync();
        Assert.Equal(14000, withOven.GetProperty("total").GetInt64());

        // The storefront's "from" price comes from the same rules.
        var menu = await api.Anonymous().GetJsonAsync("/v1/providers/sparkle-and-shine-cleaning/services");
        Assert.Equal(7000, menu[0].GetProperty("startingAmount").GetInt64());
        Assert.Equal(2, menu[0].GetProperty("addOns").GetArrayLength());
    }

    [Fact]
    public async Task Price_preview_rejects_a_scope_that_does_not_fit_the_category()
    {
        var owner = await api.SignInAsync("sparkle-owner");
        var serviceId = (await owner.GetJsonAsync($"{Organizations}/{Sparkle}/services"))[0].GetProperty("id").GetGuid();
        var response = await owner.PostJsonAsync($"/v1/provider/services/{serviceId}/price-preview", new
        {
            inputs = new { bedrooms = 99, cleaningType = "sparkly", frequency = "once", garage = true },
            addOns = new[] { "pool" },
        });
        var errors = (await response.ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors");
        foreach (var key in new[] { "inputs.bedrooms", "inputs.bathrooms", "inputs.cleaningType", "inputs.garage", "addOns" })
            Assert.True(errors.TryGetProperty(key, out _), key);
    }

    [Fact]
    public async Task Service_price_rules_are_validated_against_the_category_schema()
    {
        var (owner, providerId, _) = await NewProviderAsync();
        var response = await owner.PostJsonAsync($"{Organizations}/{providerId}/services", new
        {
            categoryId = await CategoryIdAsync("residential-cleaning"), name = "", durationMinutes = 5,
            priceRules = new { currency = "EUR", baseAmount = -5, adjustments = new object[] { new { field = "garage", kind = "perUnit", amount = 100 } } },
        });
        var errors = (await response.ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors");
        foreach (var key in new[] { "name", "durationMinutes", "priceRules.currency", "priceRules.baseAmount", "priceRules.adjustments[0].field" })
            Assert.True(errors.TryGetProperty(key, out _), key);

        var comingSoon = await owner.PostJsonAsync($"{Organizations}/{providerId}/services",
            new { categoryId = await CategoryIdAsync("handyman"), name = "Odd jobs", durationMinutes = 60 });
        await comingSoon.ShouldBeProblemAsync(422, "request.invalid");
    }

    [Fact]
    public async Task Editing_a_price_adds_a_version_and_keeps_the_old_one()
    {
        var (owner, providerId, _) = await NewProviderAsync();
        var created = await CreateServiceAsync(owner, providerId, publish: false);
        var serviceId = created.GetProperty("summary").GetProperty("id").GetGuid();
        var categoryId = created.GetProperty("summary").GetProperty("categoryId").GetGuid();
        Assert.Equal(1, created.GetProperty("priceVersion").GetInt32());

        object Body(object rules, string? rowVersion, string name = "Standard clean") =>
            new { categoryId, name, description = "", durationMinutes = 120, priceRules = rules, rowVersion };

        // Same rules, different name: no new price version.
        var renamed = await (await owner.PutJsonAsync($"/v1/provider/services/{serviceId}",
            Body(CleaningRules(), created.GetProperty("rowVersion").GetString(), "Regular clean"))).ReadJsonAsync();
        Assert.Equal(1, renamed.GetProperty("priceVersion").GetInt32());
        Assert.Equal("Regular clean", renamed.GetProperty("summary").GetProperty("name").GetString());

        var repriced = await (await owner.PutJsonAsync($"/v1/provider/services/{serviceId}",
            Body(CleaningRules(7000), renamed.GetProperty("rowVersion").GetString()))).ReadJsonAsync();
        Assert.Equal(2, repriced.GetProperty("priceVersion").GetInt32());
        Assert.Equal(7000, repriced.GetProperty("priceRules").GetProperty("baseAmount").GetInt64());

        // Both versions are kept, so earlier quotes and bookings can still be explained.
        var versions = await api.AsActorAsync(a => a.BecomeSystem(), db => db.Set<ServicePriceVersion>()
            .Where(v => v.ServiceId == serviceId).OrderBy(v => v.Version).Select(v => v.RulesJson).ToListAsync());
        Assert.Equal(2, versions.Count);
        Assert.Contains("\"baseAmount\":6000", versions[0]);
        Assert.Contains("\"baseAmount\":7000", versions[1]);

        var stale = await owner.PutJsonAsync($"/v1/provider/services/{serviceId}", Body(CleaningRules(9000), renamed.GetProperty("rowVersion").GetString()));
        await stale.ShouldBeProblemAsync(409, "resource.stale_version");
    }

    [Fact]
    public async Task Only_published_services_of_active_providers_are_public()
    {
        var (owner, providerId, slug) = await SubmittedProviderAsync();
        await ApproveAsync(providerId);
        var second = await CreateServiceAsync(owner, providerId, publish: false, CleaningRules(9000));
        var secondId = second.GetProperty("summary").GetProperty("id").GetGuid();

        Assert.Equal(1, (await api.Anonymous().GetJsonAsync($"/v1/providers/{slug}/services")).GetArrayLength());
        await owner.PostAsync($"/v1/provider/services/{secondId}/publish", null);
        Assert.Equal(2, (await api.Anonymous().GetJsonAsync($"/v1/providers/{slug}/services")).GetArrayLength());
        await owner.PostAsync($"/v1/provider/services/{secondId}/archive", null);
        Assert.Equal(1, (await api.Anonymous().GetJsonAsync($"/v1/providers/{slug}/services")).GetArrayLength());
    }

    [Fact]
    public async Task Quote_only_categories_take_services_without_price_rules()
    {
        var admin = await api.SignInAsync("admin");
        var slug = $"electrical-{Guid.NewGuid():N}"[..22];
        var category = await (await admin.PostJsonAsync("/v1/admin/categories", new { name = "Electrical repair", slug, status = "Active" })).ReadJsonAsync();
        var categoryId = category.GetProperty("id").GetGuid();
        (await admin.PostJsonAsync($"/v1/admin/categories/{categoryId}/schemas", new
        {
            pricingModelKey = "quote",
            inputSchema = new { fields = new object[] { new { key = "description", label = "Describe the job", type = "text", required = true } } },
        })).EnsureSuccessStatusCode();

        var (owner, providerId, _) = await NewProviderAsync();
        var withRules = await owner.PostJsonAsync($"{Organizations}/{providerId}/services",
            new { categoryId, name = "Repairs", durationMinutes = 60, priceRules = new { currency = "USD", baseAmount = 100 } });
        Assert.True((await withRules.ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors").TryGetProperty("priceRules", out _));

        var created = await (await owner.PostJsonAsync($"{Organizations}/{providerId}/services", new { categoryId, name = "Repairs", durationMinutes = 60 })).ReadJsonAsync();
        Assert.True(created.GetProperty("summary").GetProperty("requiresQuote").GetBoolean());
        Assert.Equal(JsonValueKind.Null, created.GetProperty("summary").GetProperty("startingAmount").ValueKind);
        var preview = await owner.PostJsonAsync($"/v1/provider/services/{created.GetProperty("summary").GetProperty("id").GetGuid()}/price-preview", new { inputs = new { description = "Fix a socket" } });
        await preview.ShouldBeProblemAsync(409, "resource.conflict");
    }

    // ---- Tenant isolation for the new data -----------------------------------------------------

    [Fact]
    public async Task Another_providers_services_and_onboarding_are_off_limits()
    {
        var owner = await api.SignInAsync("sparkle-owner");
        var service = await owner.GetJsonAsync($"/v1/provider/services/{(await owner.GetJsonAsync($"{Organizations}/{Sparkle}/services"))[0].GetProperty("id").GetGuid()}");
        var serviceId = service.GetProperty("summary").GetProperty("id").GetGuid();
        var outsider = await api.SignInAsync("lonestar-owner");

        await (await outsider.GetAsync($"{Organizations}/{Sparkle}/services")).ShouldBeProblemAsync(403, "auth.forbidden");
        await (await outsider.GetAsync($"/v1/provider/services/{serviceId}")).ShouldBeProblemAsync(403, "auth.forbidden");
        await (await outsider.PostJsonAsync($"/v1/provider/services/{serviceId}/price-preview", new { inputs = new { } })).ShouldBeProblemAsync(403, "auth.forbidden");
        await (await outsider.PostAsync($"/v1/provider/services/{serviceId}/archive", null)).ShouldBeProblemAsync(403, "auth.forbidden");
        await (await outsider.PostJsonAsync($"{Organizations}/{Sparkle}/services",
            new { categoryId = service.GetProperty("summary").GetProperty("categoryId").GetGuid(), name = "Intruder", durationMinutes = 60, priceRules = CleaningRules() }))
            .ShouldBeProblemAsync(403, "auth.forbidden");
        await (await outsider.GetAsync($"{Organizations}/{Sparkle}/onboarding")).ShouldBeProblemAsync(403, "auth.forbidden");
        await (await outsider.PutJsonAsync($"{Organizations}/{Sparkle}/service-area", new { postalCode = "75039", serviceRadiusKm = 5 })).ShouldBeProblemAsync(403, "auth.forbidden");
        await (await outsider.PutJsonAsync($"{Organizations}/{Sparkle}/slug", new { slug = "hijacked-slug" })).ShouldBeProblemAsync(403, "auth.forbidden");
        await (await outsider.PostAsync($"{Organizations}/{Sparkle}/submit", null)).ShouldBeProblemAsync(403, "auth.forbidden");

        // Staff can look and preview prices, but not change the menu.
        var staff = await api.SignInAsync("sparkle-staff");
        Assert.Equal(HttpStatusCode.OK, (await staff.GetAsync($"/v1/provider/services/{serviceId}")).StatusCode);
        await (await staff.PostAsync($"/v1/provider/services/{serviceId}/archive", null)).ShouldBeProblemAsync(403, "auth.forbidden");
        await (await staff.GetAsync($"{Organizations}/{Sparkle}/onboarding")).ShouldBeProblemAsync(403, "auth.forbidden");
    }

    [Fact]
    public async Task Database_context_blocks_writing_another_tenants_service()
    {
        await Assert.ThrowsAsync<TenantIsolationException>(() => api.AsActorAsync(
            actor => actor.SignIn(Guid.NewGuid(), PlatformRole.None, false, new Dictionary<Guid, ProviderRole> { [DemoIds.Providers.LoneStarDetailing] = ProviderRole.Owner }),
            async db =>
            {
                var service = await db.Set<Service>().FirstAsync(s => s.ProviderId == Sparkle);
                service.Name = "Hijacked";
                return await db.SaveChangesAsync();
            }));
    }
}
