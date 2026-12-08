using System.Net;
using System.Text.Json;
using Marketplace.IntegrationTests.Support;

namespace Marketplace.IntegrationTests;

/// <summary>
/// Sprint 3 acceptance: a guest finds providers near a place, sees totals for one scope,
/// compares them and saves a quote, and the same scope gives the same total everywhere.
/// Other tests add providers to the shared database, so assertions name the seeded ones.
/// </summary>
[Collection(ApiCollection.Name)]
public sealed class DiscoveryTests(MarketplaceApi api)
{
    private const string Organizations = "/v1/provider/organizations";
    private const string Sparkle = "sparkle-and-shine-cleaning"; // organization, 75039, 20 km
    private const string Maria = "marias-home-cleaning";         // individual, 75062, 12 km
    private const string Irving = "75038";
    private const string Dallas = "75204";                       // inside Sparkle's area, just outside Maria's

    // 2 bedrooms, 2 bathrooms, standard, one time: Sparkle 65 + 20 + 30 = 115.00; Maria 55 + 18 + 24 = 97.00.
    private static readonly object TwoBedTwoBath = new { bedrooms = 2, bathrooms = 2, cleaningType = "standard", frequency = "once" };
    private const long SparkleTotal = 11500;
    private const long MariaTotal = 9700;

    private static string Scope(object scope) => Uri.EscapeDataString(JsonSerializer.Serialize(scope));

    private static string SearchUrl(string location = Irving, object? scope = null, string extra = "") =>
        $"/v1/services/search?category=residential-cleaning&location={location}&scope={Scope(scope ?? TwoBedTwoBath)}&limit=50{extra}";

    private static JsonElement? Find(JsonElement offers, string providerSlug) =>
        offers.EnumerateArray().Where(o => o.GetProperty("provider").GetProperty("slug").GetString() == providerSlug)
            .Select(o => (JsonElement?)o).FirstOrDefault();

    private static long Total(JsonElement offer) => offer.GetProperty("price").GetProperty("total").GetInt64();

    private static Guid ServiceId(JsonElement offer) => offer.GetProperty("serviceId").GetGuid();

    private async Task<JsonElement> SearchAsync(string location = Irving, object? scope = null, string extra = "") =>
        await api.Anonymous().GetJsonAsync(SearchUrl(location, scope, extra));

    // ---- The acceptance journey ------------------------------------------------------------

    [Fact]
    public async Task Guest_searches_compares_and_saves_a_quote_with_the_same_total_everywhere()
    {
        var guest = api.Anonymous();

        // Search: both seeded cleaners serve Irving; totals are for exactly this scope, cheapest first.
        var search = await SearchAsync();
        Assert.Equal("Irving", search.GetProperty("place").GetProperty("city").GetString());
        Assert.Equal("USD", search.GetProperty("currency").GetString());
        Assert.Equal(["Bedrooms: 2", "Bathrooms: 2", "Type of clean: Standard", "How often: One time"],
            search.GetProperty("scope").GetProperty("answers").EnumerateArray()
                .Select(a => $"{a.GetProperty("label").GetString()}: {a.GetProperty("displayValue").GetString()}"));
        var priced = search.GetProperty("priced");
        var (sparkle, maria) = (Find(priced, Sparkle)!.Value, Find(priced, Maria)!.Value);
        Assert.Equal(SparkleTotal, Total(sparkle));
        Assert.Equal(MariaTotal, Total(maria));
        var totals = priced.EnumerateArray().Select(Total).ToList();
        Assert.Equal(totals.Order(), totals);
        Assert.True(maria.GetProperty("provider").GetProperty("isVerified").GetBoolean());
        Assert.Equal("Priced", maria.GetProperty("pricing").GetString());
        // Every total is explained by its lines.
        Assert.All(priced.EnumerateArray(), offer =>
            Assert.Equal(Total(offer), offer.GetProperty("price").GetProperty("lines").EnumerateArray().Sum(l => l.GetProperty("amount").GetInt64())));

        // Compare: the same two services, the same scope, the same totals, in the order asked for.
        var compare = await guest.GetJsonAsync(
            $"/v1/services/compare?serviceIds={ServiceId(sparkle)},{ServiceId(maria)}&location={Irving}&scope={Scope(TwoBedTwoBath)}");
        var columns = compare.GetProperty("offers").EnumerateArray().ToList();
        Assert.Equal([Sparkle, Maria], columns.Select(c => c.GetProperty("provider").GetProperty("slug").GetString()));
        Assert.Equal([SparkleTotal, MariaTotal], columns.Select(Total));
        Assert.Equal(search.GetProperty("scope").GetRawText(), compare.GetProperty("scope").GetRawText());

        // Quote: freezes that total with its lines, rule version, scope and an expiry.
        var created = await guest.PostJsonAsync("/v1/quotes", new { serviceId = ServiceId(maria), location = Irving, inputs = TwoBedTwoBath });
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var quote = await created.ReadJsonAsync();
        Assert.Equal(MariaTotal, quote.GetProperty("total").GetInt64());
        Assert.Equal(MariaTotal, quote.GetProperty("lines").EnumerateArray().Sum(l => l.GetProperty("amount").GetInt64()));
        Assert.Equal(1, quote.GetProperty("priceVersion").GetInt32());
        Assert.Equal(Maria, quote.GetProperty("providerSlug").GetString());
        Assert.Equal(4, quote.GetProperty("scope").GetArrayLength());
        Assert.Equal(JsonValueKind.Null, quote.GetProperty("taxAmount").ValueKind);
        Assert.False(quote.GetProperty("isExpired").GetBoolean());
        Assert.Equal(TimeSpan.FromMinutes(60), quote.GetProperty("expiresAtUtc").GetDateTimeOffset() - quote.GetProperty("createdAtUtc").GetDateTimeOffset());

        // Reading it back returns the same snapshot.
        var read = await guest.GetJsonAsync($"/v1/quotes/{quote.GetProperty("id").GetGuid()}");
        Assert.Equal(quote.GetProperty("lines").GetRawText(), read.GetProperty("lines").GetRawText());
        Assert.Equal(MariaTotal, read.GetProperty("total").GetInt64());
    }

    [Fact]
    public async Task Add_ons_change_the_price_of_one_service_and_the_quote_matches_the_preview()
    {
        var sparkle = Find((await SearchAsync()).GetProperty("priced"), Sparkle)!.Value;
        var body = new { location = Irving, inputs = TwoBedTwoBath, addOns = new[] { "oven" } };

        var preview = await (await api.Anonymous().PostJsonAsync($"/v1/services/{ServiceId(sparkle)}/price", body)).ReadJsonAsync();
        Assert.Equal(SparkleTotal + 2500, Total(preview.GetProperty("offer")));
        Assert.Equal(["oven"], preview.GetProperty("offer").GetProperty("selectedAddOns").EnumerateArray().Select(a => a.GetString()));

        var quote = await (await api.Anonymous().PostJsonAsync("/v1/quotes",
            new { serviceId = ServiceId(sparkle), body.location, body.inputs, body.addOns })).ReadJsonAsync();
        Assert.Equal(SparkleTotal + 2500, quote.GetProperty("total").GetInt64());
        Assert.Contains(quote.GetProperty("lines").EnumerateArray(), l => l.GetProperty("code").GetString() == "addOn:oven");

        // The price page reads the service's questions and add-ons from here.
        var details = await api.Anonymous().GetJsonAsync($"/v1/services/{ServiceId(sparkle)}");
        Assert.Equal(Sparkle, details.GetProperty("providerSlug").GetString());
        Assert.Equal(["oven", "fridge"], details.GetProperty("service").GetProperty("addOns").EnumerateArray().Select(a => a.GetProperty("key").GetString()));
        Assert.Equal(4, details.GetProperty("service").GetProperty("inputSchema").GetProperty("fields").GetArrayLength());
        await (await api.Anonymous().GetAsync($"/v1/services/{Guid.NewGuid()}")).ShouldBeProblemAsync(404, "resource.not_found");

        var unknown = await api.Anonymous().PostJsonAsync("/v1/quotes",
            new { serviceId = ServiceId(sparkle), location = Irving, inputs = TwoBedTwoBath, addOns = new[] { "pool" } });
        Assert.True((await unknown.ShouldBeProblemAsync(422, "request.invalid")).GetProperty("errors").TryGetProperty("addOns", out _));
    }

    // ---- Filters, sorting and paging -------------------------------------------------------

    [Fact]
    public async Task Filters_by_provider_type_and_highest_total_and_sorts_by_distance()
    {
        var individuals = (await SearchAsync(extra: "&providerType=individual")).GetProperty("priced");
        Assert.NotNull(Find(individuals, Maria));
        Assert.Null(Find(individuals, Sparkle));
        Assert.All(individuals.EnumerateArray(), o => Assert.Equal("individual", o.GetProperty("provider").GetProperty("typeKey").GetString()));

        var affordable = (await SearchAsync(extra: "&maxTotal=10000")).GetProperty("priced");
        Assert.NotNull(Find(affordable, Maria));
        Assert.Null(Find(affordable, Sparkle));
        Assert.All(affordable.EnumerateArray(), o => Assert.True(Total(o) <= 10000));

        var byDistance = (await SearchAsync(extra: "&sort=Distance")).GetProperty("priced").EnumerateArray()
            .Select(o => o.GetProperty("provider").GetProperty("distanceMeters").GetInt32()).ToList();
        Assert.Equal(byDistance.Order(), byDistance);
    }

    [Fact]
    public async Task Pages_with_a_cursor_and_rejects_a_foreign_one()
    {
        var all = (await SearchAsync()).GetProperty("priced").EnumerateArray().Select(ServiceId).ToList();
        Assert.True(all.Count >= 2);

        var first = await api.Anonymous().GetJsonAsync(SearchUrl().Replace("&limit=50", "&limit=1"));
        Assert.Equal(all.Count, first.GetProperty("totalPriced").GetInt32());
        Assert.Equal(all[0], ServiceId(Assert.Single(first.GetProperty("priced").EnumerateArray())));
        var cursor = first.GetProperty("nextCursor").GetString();
        var second = await api.Anonymous().GetJsonAsync(SearchUrl().Replace("&limit=50", "&limit=1") + $"&cursor={cursor}");
        Assert.Equal(all[1], ServiceId(Assert.Single(second.GetProperty("priced").EnumerateArray())));

        var bad = await (await api.Anonymous().GetAsync(SearchUrl() + "&cursor=tampered")).ShouldBeProblemAsync(422, "request.invalid");
        Assert.True(bad.GetProperty("errors").TryGetProperty("cursor", out _));
    }

    // ---- Location --------------------------------------------------------------------------

    [Fact]
    public async Task Only_providers_whose_area_covers_the_place_are_listed_unless_nearby_is_asked_for()
    {
        // Dallas 75204 is inside Sparkle's 20 km but beyond Maria's 12 km.
        var search = await SearchAsync(Dallas);
        Assert.NotNull(Find(search.GetProperty("priced"), Sparkle));
        Assert.Null(Find(search.GetProperty("priced"), Maria));
        Assert.False(search.GetProperty("includesNearby").GetBoolean());
        Assert.True(search.GetProperty("nearbyOutsideAreaCount").GetInt32() >= 1);

        var wider = await SearchAsync(Dallas, extra: "&nearby=true");
        var maria = Find(wider.GetProperty("priced"), Maria)!.Value;
        Assert.False(maria.GetProperty("provider").GetProperty("insideServiceArea").GetBoolean());
        Assert.True(Find(wider.GetProperty("priced"), Sparkle)!.Value.GetProperty("provider").GetProperty("insideServiceArea").GetBoolean());

        // A price can be previewed there, but not saved as a quote the provider is bound to.
        var body = new { serviceId = ServiceId(maria), location = Dallas, inputs = TwoBedTwoBath };
        Assert.Equal(HttpStatusCode.OK, (await api.Anonymous().PostJsonAsync($"/v1/services/{ServiceId(maria)}/price", body)).StatusCode);
        var refused = await (await api.Anonymous().PostJsonAsync("/v1/quotes", body)).ShouldBeProblemAsync(422, "request.invalid");
        Assert.Contains("does not usually travel", refused.GetProperty("errors").GetProperty("location")[0].GetString());
    }

    [Fact]
    public async Task Resolves_postal_codes_and_cities_and_rejects_unknown_places()
    {
        var byCode = await api.Anonymous().GetJsonAsync("/v1/locations?query=75062");
        Assert.Equal(("Irving", "TX", "75062"), (byCode.GetProperty("city").GetString(), byCode.GetProperty("region").GetString(), byCode.GetProperty("postalCode").GetString()));
        Assert.Equal("Coppell", (await api.Anonymous().GetJsonAsync("/v1/locations?query=coppell,%20tx")).GetProperty("city").GetString());

        foreach (var url in new[] { "/v1/locations?query=99999", "/v1/locations", SearchUrl("Atlantis") })
        {
            var problem = await (await api.Anonymous().GetAsync(url)).ShouldBeProblemAsync(422, "request.invalid");
            Assert.True(problem.GetProperty("errors").TryGetProperty("location", out _));
        }
    }

    // ---- Scope validation ------------------------------------------------------------------

    [Fact]
    public async Task An_incomplete_or_malformed_scope_is_rejected_field_by_field()
    {
        var missing = await (await api.Anonymous().GetAsync(SearchUrl(scope: new { bedrooms = 2, bathrooms = 0, cleaningType = "sparkly", pool = true })))
            .ShouldBeProblemAsync(422, "request.invalid");
        var errors = missing.GetProperty("errors");
        Assert.Equal(["inputs.bathrooms", "inputs.cleaningType", "inputs.frequency", "inputs.pool"], errors.EnumerateObject().Select(e => e.Name).Order());

        var malformed = await (await api.Anonymous().GetAsync(
            $"/v1/services/search?category=residential-cleaning&location={Irving}&scope=%5B1%2C2%5D")).ShouldBeProblemAsync(422, "request.invalid");
        Assert.True(malformed.GetProperty("errors").TryGetProperty("scope", out _));
    }

    [Fact]
    public async Task Unknown_and_unopened_categories_are_not_searchable()
    {
        await (await api.Anonymous().GetAsync($"/v1/services/search?category=dog-walking&location={Irving}&scope=%7B%7D")).ShouldBeProblemAsync(404, "resource.not_found");
        await (await api.Anonymous().GetAsync($"/v1/services/search?category=handyman&location={Irving}&scope=%7B%7D")).ShouldBeProblemAsync(409, "resource.conflict");
        var none = await (await api.Anonymous().GetAsync($"/v1/services/search?location={Irving}")).ShouldBeProblemAsync(422, "request.invalid");
        Assert.True(none.GetProperty("errors").TryGetProperty("category", out _));
    }

    // ---- Comparison ------------------------------------------------------------------------

    [Fact]
    public async Task Comparison_is_capped_and_only_compares_like_with_like()
    {
        var cleaning = (await SearchAsync()).GetProperty("priced").EnumerateArray().Select(ServiceId).ToList();
        var detailing = (await api.Anonymous().GetJsonAsync(
            $"/v1/services/search?category=mobile-car-detailing&location={Irving}&scope={Scope(new { vehicleType = "suv", package = "full" })}"))
            .GetProperty("priced").EnumerateArray().First();
        Assert.Equal(4900 + 1500 + 10000, Total(detailing));

        var tooMany = string.Join(',', cleaning.Take(2).Append(Guid.NewGuid()).Append(Guid.NewGuid()));
        var capped = await (await api.Anonymous().GetAsync($"/v1/services/compare?serviceIds={tooMany}&location={Irving}&scope={Scope(TwoBedTwoBath)}"))
            .ShouldBeProblemAsync(422, "request.invalid");
        Assert.Contains("at most 3", capped.GetProperty("errors").GetProperty("serviceIds")[0].GetString());

        var mixed = await (await api.Anonymous().GetAsync(
            $"/v1/services/compare?serviceIds={cleaning[0]},{ServiceId(detailing)}&location={Irving}&scope={Scope(TwoBedTwoBath)}"))
            .ShouldBeProblemAsync(422, "request.invalid");
        Assert.Contains("same kind", mixed.GetProperty("errors").GetProperty("serviceIds")[0].GetString());

        await (await api.Anonymous().GetAsync($"/v1/services/compare?serviceIds={Guid.NewGuid()}&location={Irving}&scope={Scope(TwoBedTwoBath)}"))
            .ShouldBeProblemAsync(404, "resource.not_found");
        await (await api.Anonymous().GetAsync($"/v1/services/compare?serviceIds=abc&location={Irving}&scope={Scope(TwoBedTwoBath)}"))
            .ShouldBeProblemAsync(422, "request.invalid");
    }

    // ---- Text search -----------------------------------------------------------------------

    [Fact]
    public async Task Businesses_that_have_not_joined_are_listed_from_the_outside_source_and_never_stored()
    {
        const string url = "/v1/listings/outside?category=residential-cleaning&location=75038";
        var first = await api.Anonymous().GetJsonAsync(url);
        Assert.Equal("Sample directory", first.GetProperty("sourceName").GetString());
        Assert.True(first.GetProperty("isSample").GetBoolean());
        Assert.Equal("Irving", first.GetProperty("place").GetProperty("city").GetString());
        var listings = first.GetProperty("listings").EnumerateArray().ToList();
        Assert.Equal(5, listings.Count);
        Assert.All(listings, l => Assert.EndsWith("(sample)", l.GetProperty("name").GetString()));
        Assert.Contains(listings, l => l.GetProperty("name").GetString() == "Irving Cleaning Co. (sample)");

        // Asking again gives the same businesses, so a page does not reshuffle on reload.
        var second = await api.Anonymous().GetJsonAsync(url);
        Assert.Equal(listings.Select(l => l.GetProperty("externalId").GetString()), second.GetProperty("listings").EnumerateArray().Select(l => l.GetProperty("externalId").GetString()));

        // A category nobody has joined yet is exactly where outside businesses help most.
        var handyman = await api.Anonymous().GetJsonAsync("/v1/listings/outside?category=handyman&location=75038");
        Assert.NotEmpty(handyman.GetProperty("listings").EnumerateArray());

        // None of them became a provider of ours.
        Assert.Empty((await api.Anonymous().GetJsonAsync("/v1/search?q=Northside")).GetProperty("providers").EnumerateArray());

        await (await api.Anonymous().GetAsync("/v1/listings/outside?category=residential-cleaning")).ShouldBeProblemAsync(422, "request.invalid");
        await (await api.Anonymous().GetAsync("/v1/listings/outside?location=75038")).ShouldBeProblemAsync(422, "request.invalid");
        Assert.Equal(HttpStatusCode.NotFound, (await api.Anonymous().GetAsync("/v1/listings/outside?category=no-such-thing&location=75038")).StatusCode);
    }

    [Fact]
    public async Task Text_search_finds_services_by_synonym_and_providers_by_name()
    {
        var maid = await api.Anonymous().GetJsonAsync("/v1/search?q=maid");
        Assert.Equal("residential-cleaning", Assert.Single(maid.GetProperty("categories").EnumerateArray()).GetProperty("slug").GetString());

        var phrase = await api.Anonymous().GetJsonAsync("/v1/search?q=car%20wash%20near%20me");
        Assert.Equal("mobile-car-detailing", phrase.GetProperty("categories")[0].GetProperty("slug").GetString());

        var byName = await api.Anonymous().GetJsonAsync("/v1/search?q=sparkle");
        var provider = Assert.Single(byName.GetProperty("providers").EnumerateArray(), p => p.GetProperty("slug").GetString() == Sparkle);
        Assert.Equal("Irving", provider.GetProperty("city").GetString());

        var comingSoon = await api.Anonymous().GetJsonAsync("/v1/search?q=repairs");
        Assert.Equal("ComingSoon", comingSoon.GetProperty("categories")[0].GetProperty("status").GetString());

        await (await api.Anonymous().GetAsync("/v1/search?q=x")).ShouldBeProblemAsync(422, "request.invalid");
    }

    // ---- Quotes are snapshots --------------------------------------------------------------

    private static object Rules(long basePrice) => new
    {
        currency = "USD", baseAmount = basePrice,
        adjustments = new object[] { new { field = "bedrooms", kind = "perUnit", amount = 1000 }, new { field = "bathrooms", kind = "perUnit", amount = 1500 } },
    };

    /// <summary>A new business with one published cleaning service, optionally approved by an admin.</summary>
    private async Task<(HttpClient Owner, Guid ProviderId, string Slug, Guid ServiceId, JsonElement Service)> NewCleanerAsync(bool approve)
    {
        var owner = api.NewUser(out _);
        var provider = await (await owner.PostJsonAsync(Organizations,
            new { typeKey = "organization", displayName = $"Quote Test {Guid.NewGuid():N}"[..24], timeZoneId = "America/Chicago" })).ReadJsonAsync();
        var providerId = provider.GetProperty("id").GetGuid();
        (await owner.PutJsonAsync($"{Organizations}/{providerId}", new
        {
            displayName = provider.GetProperty("displayName").GetString(), about = "A fictional cleaner for quote tests.",
            timeZoneId = "America/Chicago", rowVersion = provider.GetProperty("rowVersion").GetString(),
        })).EnsureSuccessStatusCode();
        (await owner.PutJsonAsync($"{Organizations}/{providerId}/service-area", new { postalCode = Irving, serviceRadiusKm = 10 })).EnsureSuccessStatusCode();
        (await owner.PutJsonAsync($"{Organizations}/{providerId}/verification", new { legalName = "Quote Test LLC (fictional)" })).EnsureSuccessStatusCode();
        var categoryId = (await api.Anonymous().GetJsonAsync("/v1/categories/residential-cleaning")).GetProperty("category").GetProperty("id").GetGuid();
        var service = await (await owner.PostJsonAsync($"{Organizations}/{providerId}/services",
            new { categoryId, name = "Tidy up", description = "A fictional service.", durationMinutes = 90, priceRules = Rules(5000) })).ReadJsonAsync();
        var serviceId = service.GetProperty("summary").GetProperty("id").GetGuid();
        service = await (await owner.PostAsync($"/v1/provider/services/{serviceId}/publish", null)).ReadJsonAsync();
        (await owner.PostAsync($"{Organizations}/{providerId}/submit", null)).EnsureSuccessStatusCode();
        if (approve)
            (await (await api.SignInAsync("admin")).PostJsonAsync($"/v1/admin/providers/{providerId}/review",
                new { decision = "Approve", reason = "Checked for a test." })).EnsureSuccessStatusCode();
        return (owner, providerId, provider.GetProperty("slug").GetString()!, serviceId, service);
    }

    [Fact]
    public async Task A_quote_keeps_its_price_after_the_provider_changes_theirs()
    {
        var (owner, _, slug, serviceId, service) = await NewCleanerAsync(approve: true);
        var quote = await (await api.Anonymous().PostJsonAsync("/v1/quotes", new { serviceId, location = Irving, inputs = TwoBedTwoBath })).ReadJsonAsync();
        Assert.Equal(5000 + 2000 + 3000, quote.GetProperty("total").GetInt64());

        // The provider raises the base price: a new price version, used by every new search.
        (await owner.PutJsonAsync($"/v1/provider/services/{serviceId}", new
        {
            name = "Tidy up", description = "A fictional service.", durationMinutes = 90, priceRules = Rules(8000),
            rowVersion = service.GetProperty("rowVersion").GetString(),
        })).EnsureSuccessStatusCode();
        Assert.Equal(8000 + 2000 + 3000, Total(Find((await SearchAsync()).GetProperty("priced"), slug)!.Value));

        var kept = await api.Anonymous().GetJsonAsync($"/v1/quotes/{quote.GetProperty("id").GetGuid()}");
        Assert.Equal(10000, kept.GetProperty("total").GetInt64());
        Assert.Equal(1, kept.GetProperty("priceVersion").GetInt32());
        var fresh = await (await api.Anonymous().PostJsonAsync("/v1/quotes", new { serviceId, location = Irving, inputs = TwoBedTwoBath })).ReadJsonAsync();
        Assert.Equal((13000, 2), (fresh.GetProperty("total").GetInt64(), fresh.GetProperty("priceVersion").GetInt32()));
    }

    [Fact]
    public async Task A_signed_in_consumers_quote_is_private_to_them_the_provider_and_staff()
    {
        var (owner, _, _, serviceId, _) = await NewCleanerAsync(approve: true);
        var consumer = api.NewUser(out _);
        var quote = await (await consumer.PostJsonAsync("/v1/quotes", new { serviceId, location = Irving, inputs = TwoBedTwoBath })).ReadJsonAsync();
        var url = $"/v1/quotes/{quote.GetProperty("id").GetGuid()}";

        Assert.Equal(HttpStatusCode.OK, (await consumer.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await owner.GetAsync(url)).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await (await api.SignInAsync("support")).GetAsync(url)).StatusCode);
        await (await api.Anonymous().GetAsync(url)).ShouldBeProblemAsync(404, "resource.not_found");
        await (await api.NewUser(out _).GetAsync(url)).ShouldBeProblemAsync(404, "resource.not_found");
        await (await api.Anonymous().GetAsync($"/v1/quotes/{Guid.NewGuid()}")).ShouldBeProblemAsync(404, "resource.not_found");
    }

    [Fact]
    public async Task Providers_that_are_not_public_and_services_that_are_not_published_never_appear()
    {
        // Published service, but the business is still waiting for review.
        var (owner, _, slug, serviceId, _) = await NewCleanerAsync(approve: false);
        var search = await SearchAsync();
        Assert.Null(Find(search.GetProperty("priced"), slug));
        Assert.Null(Find(search.GetProperty("quoteRequired"), slug));
        var hidden = await api.Anonymous().PostJsonAsync("/v1/quotes", new { serviceId, location = Irving, inputs = TwoBedTwoBath });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, hidden.StatusCode);
        Assert.DoesNotContain((await api.Anonymous().GetJsonAsync("/v1/search?q=Quote%20Test")).GetProperty("providers").EnumerateArray(),
            p => p.GetProperty("slug").GetString() == slug);

        // Approved business, archived service.
        var (activeOwner, _, activeSlug, activeServiceId, _) = await NewCleanerAsync(approve: true);
        Assert.NotNull(Find((await SearchAsync()).GetProperty("priced"), activeSlug));
        (await activeOwner.PostAsync($"/v1/provider/services/{activeServiceId}/archive", null)).EnsureSuccessStatusCode();
        Assert.Null(Find((await SearchAsync()).GetProperty("priced"), activeSlug));
        await (await api.Anonymous().PostJsonAsync("/v1/quotes", new { serviceId = activeServiceId, location = Irving, inputs = TwoBedTwoBath }))
            .ShouldBeProblemAsync(404, "resource.not_found");
        await (await api.Anonymous().GetAsync($"/v1/services/{activeServiceId}")).ShouldBeProblemAsync(404, "resource.not_found");
        await (await api.Anonymous().GetAsync($"/v1/services/{serviceId}")).ShouldBeProblemAsync(404, "resource.not_found");
        _ = owner;
    }
}
