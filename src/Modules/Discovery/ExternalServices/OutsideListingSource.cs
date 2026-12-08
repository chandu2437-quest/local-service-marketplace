using Marketplace.Modules.Discovery.BusinessObjects;

namespace Marketplace.Modules.Discovery.ExternalServices;

/// <summary>
/// Somewhere outside the platform that knows local businesses (a licensed listings service).
/// Implementations fetch on demand and must not write what they receive to the database.
/// </summary>
public interface IOutsideListingSource
{
    OutsideListingSource Info { get; }

    Task<IReadOnlyList<OutsideListing>> SearchAsync(OutsideListingQuery query, CancellationToken cancellationToken);
}

/// <summary>
/// Invented businesses for development and the preview, so the pages can be built and tried
/// before a real source is connected. The same question always gets the same answer.
/// Phone numbers use the reserved 555-01xx range and websites the reserved .example domain.
/// </summary>
internal sealed class SandboxOutsideListingSource : IOutsideListingSource
{
    private static readonly (string Pattern, string Street)[] Templates =
    [
        ("{0} {1} Co.", "Main St"),
        ("Northside {1} Pros", "Belt Line Rd"),
        ("Lone Star {1} Services", "MacArthur Blvd"),
        ("{0} Family {1}", "Story Rd"),
        ("Metroplex {1} Experts", "O'Connor Rd"),
    ];

    public OutsideListingSource Info { get; } = new("sandbox", "Sample directory", IsSample: true);

    public Task<IReadOnlyList<OutsideListing>> SearchAsync(OutsideListingQuery query, CancellationToken cancellationToken)
    {
        var listings = Templates.Select((template, index) =>
        {
            var name = string.Format(template.Pattern, query.Place.City, query.CategoryName);
            var seed = Seed($"{name}|{query.Place.PostalCode}");
            var slug = new string([.. name.ToLowerInvariant().Where(char.IsAsciiLetterOrDigit)]);
            return new OutsideListing(
                ExternalId: $"sbx-{seed:x8}",
                Name: $"{name} (sample)",
                Address: $"{100 + seed % 900} {template.Street}, {query.Place.City}, {query.Place.Region} {query.Place.PostalCode}",
                Rating: index == 3 ? null : 3.6 + seed % 14 / 10.0,
                RatingCount: index == 3 ? null : (int)(5 + seed % 240),
                Phone: $"(972) 555-01{seed % 100:00}",
                WebsiteUrl: index == 1 ? null : $"https://{slug}.example/",
                SourceUrl: null);
        });
        return Task.FromResult<IReadOnlyList<OutsideListing>>([.. listings.Take(query.Max)]);
    }

    /// <summary>A stable number from text (string.GetHashCode changes between runs).</summary>
    private static uint Seed(string text)
    {
        var hash = 2166136261;
        foreach (var c in text) hash = (hash ^ c) * 16777619;
        return hash;
    }
}

/// <summary>Used while outside listings are switched off.</summary>
internal sealed class NoOutsideListingSource : IOutsideListingSource
{
    public OutsideListingSource Info { get; } = new("none", "", IsSample: false);

    public Task<IReadOnlyList<OutsideListing>> SearchAsync(OutsideListingQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<OutsideListing>>([]);
}
