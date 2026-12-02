using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.Modules.Discovery.BusinessObjects;
using Marketplace.Modules.Pricing.BusinessObjects;
using Marketplace.SharedKernel.ModuleContracts;

namespace Marketplace.UnitTests.Discovery;

public sealed class SearchRulesTests
{
    private static SearchOffer Offer(string name, long? total, double distance, string type = "organization", OfferPricing pricing = OfferPricing.Priced)
    {
        var price = total is null ? null : new PriceBreakdown("USD", [new PriceLine("base", "Base price", total.Value)], total.Value, false, total.Value);
        return new SearchOffer(
            new ServiceOffer(Guid.NewGuid(), Guid.NewGuid(), name + " service", "", 60, pricing, price, Guid.NewGuid(), 1, [], []),
            new NearbyProvider(Guid.NewGuid(), name.ToLowerInvariant(), name, type, type, true, "Irving", "TX", distance, true));
    }

    private static string[] Names(IEnumerable<SearchOffer> offers) => [.. offers.Select(o => o.Provider.DisplayName)];

    [Fact]
    public void Price_order_is_cheapest_first_with_distance_breaking_ties()
    {
        var offers = new[] { Offer("Far", 9000, 9000), Offer("Dear", 12000, 100), Offer("Near", 9000, 500) };
        Assert.Equal(["Near", "Far", "Dear"], Names(SearchRules.FilterAndSort(offers, null, null, SearchSort.Price)));
    }

    [Fact]
    public void Distance_order_is_nearest_first()
    {
        var offers = new[] { Offer("Far", 5000, 9000), Offer("Near", 12000, 500) };
        Assert.Equal(["Near", "Far"], Names(SearchRules.FilterAndSort(offers, null, null, SearchSort.Distance)));
    }

    [Fact]
    public void Quote_only_listings_never_enter_the_price_order()
    {
        var offers = new[]
        {
            Offer("Priced", 9000, 100), Offer("Quote", null, 50, pricing: OfferPricing.QuoteRequired),
            Offer("Older", null, 60, pricing: OfferPricing.ScopeDiffers),
        };
        Assert.Equal(["Priced"], Names(SearchRules.FilterAndSort(offers, null, null, SearchSort.Price)));
        Assert.Equal(["Quote", "Older"], Names(SearchRules.QuoteOnly(offers, null)));
    }

    [Fact]
    public void Filters_by_provider_type_and_highest_total()
    {
        var offers = new[] { Offer("Solo", 9000, 100, "individual"), Offer("Team", 8000, 100), Offer("Pricey", 20000, 100, "individual") };
        Assert.Equal(["Solo", "Pricey"], Names(SearchRules.FilterAndSort(offers, "individual", null, SearchSort.Price)));
        Assert.Equal(["Team", "Solo"], Names(SearchRules.FilterAndSort(offers, null, 9000, SearchSort.Price)));
        Assert.Equal(["Solo"], Names(SearchRules.FilterAndSort(offers, "individual", 9000, SearchSort.Price)));
    }

    [Fact]
    public void Pages_through_every_item_exactly_once()
    {
        var all = Enumerable.Range(1, 5).ToList();
        var (first, next) = SearchRules.Page(all, null, 2);
        var (second, nextAgain) = SearchRules.Page(all, next, 2);
        var (third, end) = SearchRules.Page(all, nextAgain, 2);
        Assert.Equal([1, 2, 3, 4, 5], [.. first, .. second, .. third]);
        Assert.Null(end);
    }

    [Theory]
    [InlineData("not-a-cursor")]
    [InlineData("bzotNQ")] // "o:-5"
    [InlineData("!!!")]
    public void A_cursor_that_is_not_ours_is_rejected(string cursor) =>
        Assert.Throws<FormatException>(() => SearchRules.DecodeCursor(cursor));
}

public sealed class TextSearchRulesTests
{
    private static readonly CategorySummary[] Categories =
    [
        new(Guid.NewGuid(), null, "residential-cleaning", "Cleaning", "", CategoryStatus.Active, ["maid", "housekeeping", "house cleaning"], 1, "calculated"),
        new(Guid.NewGuid(), null, "mobile-car-detailing", "Car care", "", CategoryStatus.Active, ["car wash", "detailing"], 1, "fixed"),
        new(Guid.NewGuid(), null, "handyman", "Handyman", "", CategoryStatus.ComingSoon, ["repairs", "fix"], null, null),
    ];

    private static string[] Find(string text) => [.. TextSearchRules.MatchCategories(Categories, text).Select(c => c.Slug)];

    [Theory]
    [InlineData("cleaning", "residential-cleaning")]
    [InlineData("MAID", "residential-cleaning")]
    [InlineData("house cleaning in irving", "residential-cleaning")]
    [InlineData("car wash near me", "mobile-car-detailing")]
    [InlineData("detail", "mobile-car-detailing")]
    [InlineData("repairs", "handyman")]
    public void Finds_a_service_by_name_synonym_or_phrase(string text, string expected) => Assert.Equal([expected], Find(text));

    [Fact]
    public void Exact_matches_come_before_partial_ones()
    {
        // "car" is a prefix of "car care" and of "car wash"; "clean" only starts "cleaning".
        Assert.Equal(["mobile-car-detailing"], Find("car"));
        Assert.Equal("residential-cleaning", Find("clean")[0]);
    }

    [Theory]
    [InlineData("")]
    [InlineData("x")]
    [InlineData("plumbing")]
    [InlineData("scar washer")] // not at a word boundary
    public void Finds_nothing_for_unrelated_or_too_short_text(string text) => Assert.Empty(Find(text));
}

public sealed class OfferRulesTests
{
    [Fact]
    public void Describes_answers_in_schema_order_with_the_words_a_person_sees()
    {
        var schema = new InputSchemaDefinition(
        [
            new("bedrooms", "Bedrooms", InputFieldTypes.Integer, Required: true),
            new("pets", "Pets at home", InputFieldTypes.Boolean),
            new("cleaningType", "Type of clean", InputFieldTypes.Choice, Options: [new("deep", "Deep clean")]),
            new("notes", "Notes", InputFieldTypes.Text),
        ]);
        var values = new Dictionary<string, ScopeValue>
        {
            ["cleaningType"] = new(Text: "deep"), ["pets"] = new(Flag: true), ["bedrooms"] = new(Number: 2),
        };

        var answers = OfferRules.Describe(schema, values);

        Assert.Equal(["Bedrooms: 2", "Pets at home: Yes", "Type of clean: Deep clean"], answers.Select(a => $"{a.Label}: {a.DisplayValue}"));
        Assert.Equal(["2", "true", "deep"], answers.Select(a => a.Value));
        Assert.Equal(2m, OfferRules.ToValues(values)["bedrooms"]);
    }
}

public sealed class QuoteSnapshotTests
{
    [Fact]
    public void A_quote_expires_at_its_expiry_instant()
    {
        var created = new DateTimeOffset(2026, 12, 1, 10, 0, 0, TimeSpan.Zero);
        var quote = new QuoteSnapshot(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), 1, null,
            "Home cleaning", "Sparkle", "Cleaning", 120, [], [], [], "USD", 11500, false, null, 11500, "75038", "Irving", "TX",
            created, created.AddMinutes(60));

        Assert.False(quote.IsExpiredAt(created.AddMinutes(59)));
        Assert.True(quote.IsExpiredAt(created.AddMinutes(60)));
    }
}
