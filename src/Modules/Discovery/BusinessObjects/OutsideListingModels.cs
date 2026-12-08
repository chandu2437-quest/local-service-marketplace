using Marketplace.SharedKernel.ModuleContracts;

namespace Marketplace.Modules.Discovery.BusinessObjects;

/// <summary>
/// A business that has not joined the platform, as an outside source describes it right now.
/// Nothing here is stored: sources such as Google allow keeping only their identifier, so the
/// details are fetched each time and shown with the source named.
/// </summary>
/// <param name="ExternalId">The source's own identifier for the business.</param>
/// <param name="SourceUrl">The business on the source's own site, when it has one.</param>
public sealed record OutsideListing(
    string ExternalId, string Name, string? Address, double? Rating, int? RatingCount, string? Phone, string? WebsiteUrl, string? SourceUrl);

/// <param name="Name">How the source must be credited on screen.</param>
/// <param name="IsSample">True for the sandbox source, whose businesses are invented.</param>
public sealed record OutsideListingSource(string Key, string Name, bool IsSample);

/// <summary>What to look for: a kind of service near a place.</summary>
public sealed record OutsideListingQuery(string CategoryName, PlaceRef Place, int Max);

/// <param name="Source">Null while outside listings are switched off or the source could not be reached.</param>
public sealed record OutsideListings(PlaceRef Place, OutsideListingSource? Source, IReadOnlyList<OutsideListing> Listings);

public static class OutsideListingRules
{
    public const string None = "None";
    public const string Sandbox = "Sandbox";

    /// <summary>Removes entries a page could not show safely and caps the list.</summary>
    public static IReadOnlyList<OutsideListing> Clean(IEnumerable<OutsideListing> listings, int max) =>
        [.. listings
            .Where(l => !string.IsNullOrWhiteSpace(l.ExternalId) && !string.IsNullOrWhiteSpace(l.Name))
            .DistinctBy(l => l.ExternalId)
            .Select(l => l with
            {
                Name = l.Name.Trim(),
                Rating = l.Rating is >= 0 and <= 5 ? l.Rating : null,
                RatingCount = l.RatingCount is >= 0 ? l.RatingCount : null,
                WebsiteUrl = WebUrl(l.WebsiteUrl),
                SourceUrl = WebUrl(l.SourceUrl),
            })
            .Take(Math.Max(max, 0))];

    /// <summary>Only ordinary web addresses become links; anything else (javascript:, data:) is dropped.</summary>
    public static string? WebUrl(string? value) =>
        Uri.TryCreate(value, UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttps || uri.Scheme == Uri.UriSchemeHttp) ? uri.ToString() : null;
}
