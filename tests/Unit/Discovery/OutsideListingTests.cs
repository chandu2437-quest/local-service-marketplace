using Marketplace.Modules.Discovery.BusinessObjects;
using Marketplace.Modules.Discovery.ExternalServices;
using Marketplace.SharedKernel.ModuleContracts;

namespace Marketplace.UnitTests.Discovery;

public sealed class OutsideListingTests
{
    private static readonly PlaceRef Irving = new("Irving", "TX", "75038", "US", 32.87, -96.99);

    private static OutsideListing Listing(string id, string name = "Acme", double? rating = 4.5, int? count = 10, string? website = "https://acme.example/", string? source = null) =>
        new(id, name, "1 Main St", rating, count, "(972) 555-0100", website, source);

    [Fact]
    public void Entries_without_an_id_or_name_and_repeats_are_dropped_and_the_list_is_capped()
    {
        var cleaned = OutsideListingRules.Clean(
            [Listing("a", "  Acme  "), Listing("a", "Acme again"), Listing("", "No id"), Listing("b", " "), Listing("c"), Listing("d")], max: 2);

        Assert.Equal(["a", "c"], cleaned.Select(l => l.ExternalId));
        Assert.Equal("Acme", cleaned[0].Name);
        Assert.Empty(OutsideListingRules.Clean([Listing("a")], max: -1));
    }

    [Theory]
    [InlineData("https://acme.example/menu", "https://acme.example/menu")]
    [InlineData("http://acme.example", "http://acme.example/")]
    [InlineData("javascript:alert(1)", null)]
    [InlineData("data:text/html,x", null)]
    [InlineData("acme.example", null)]
    [InlineData(null, null)]
    public void Only_web_addresses_become_links(string? given, string? expected)
    {
        var cleaned = Assert.Single(OutsideListingRules.Clean([Listing("a", website: given, source: given)], 5));
        Assert.Equal((expected, expected), (cleaned.WebsiteUrl, cleaned.SourceUrl));
    }

    [Theory]
    [InlineData(4.5, 12, 4.5, 12)]
    [InlineData(7.0, -3, null, null)]
    [InlineData(-1.0, 0, null, 0)]
    public void Impossible_ratings_are_left_out_rather_than_shown(double rating, int count, double? expectedRating, int? expectedCount)
    {
        var cleaned = Assert.Single(OutsideListingRules.Clean([Listing("a", rating: rating, count: count)], 5));
        Assert.Equal((expectedRating, expectedCount), (cleaned.Rating, cleaned.RatingCount));
    }

    [Fact]
    public async Task The_sample_source_invents_the_same_labelled_businesses_every_time()
    {
        var source = new SandboxOutsideListingSource();
        var query = new OutsideListingQuery("Moving", Irving, 5);
        var first = await source.SearchAsync(query, CancellationToken.None);
        var second = await source.SearchAsync(query, CancellationToken.None);

        Assert.True(source.Info.IsSample);
        Assert.Equal(first, second);
        Assert.Equal(5, first.Count);
        Assert.Equal(5, first.Select(l => l.ExternalId).Distinct().Count());
        Assert.All(first, l =>
        {
            Assert.EndsWith("(sample)", l.Name);
            Assert.Matches(@"^\(972\) 555-01\d\d$", l.Phone);
            Assert.True(l.WebsiteUrl is null || new Uri(l.WebsiteUrl).Host.EndsWith(".example"));
            Assert.True(l.Rating is null or (>= 3.6 and <= 5));
        });
        Assert.Equal(first, OutsideListingRules.Clean(first, 5));
        Assert.Equal(2, (await source.SearchAsync(query with { Max = 2 }, CancellationToken.None)).Count);
        Assert.NotEqual(first[0].ExternalId, (await source.SearchAsync(query with { Place = Irving with { PostalCode = "75019", City = "Coppell" } }, CancellationToken.None))[0].ExternalId);
    }
}
