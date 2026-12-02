using System.Buffers.Text;
using System.Text;
using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.SharedKernel.ModuleContracts;

namespace Marketplace.Modules.Discovery.BusinessObjects;

public enum SearchSort
{
    /// <summary>Lowest total first.</summary>
    Price = 0,
    /// <summary>Nearest provider first.</summary>
    Distance = 1,
}

/// <summary>A priced (or quote-only) service together with who offers it and how far away they are.</summary>
public sealed record SearchOffer(ServiceOffer Service, NearbyProvider Provider);

public sealed record ServiceSearchResult(
    OfferScope Scope, PlaceRef Place, string Currency,
    IReadOnlyList<SearchOffer> Priced, int TotalPriced, string? NextCursor,
    IReadOnlyList<SearchOffer> QuoteRequired, bool IncludesNearby, int NearbyOutsideAreaCount);

public sealed record ComparisonResult(OfferScope Scope, PlaceRef Place, string Currency, IReadOnlyList<SearchOffer> Offers);

public sealed record CategoryMatch(string Slug, string Name, string Description, CategoryStatus Status, int ActiveProviderCount);

public sealed record TextSearchResult(IReadOnlyList<CategoryMatch> Categories, IReadOnlyList<ProviderNameMatch> Providers);

public static class SearchRules
{
    /// <summary>
    /// Exact-price offers only, so a price sort never mixes in listings that still need a quote.
    /// Ties fall back to distance and then name, so paging is stable.
    /// </summary>
    public static IReadOnlyList<SearchOffer> FilterAndSort(IEnumerable<SearchOffer> offers, string? providerType, long? maxTotal, SearchSort sort)
    {
        var priced = offers.Where(o => o.Service.Pricing == OfferPricing.Priced && o.Service.Price is not null)
            .Where(o => providerType is null || o.Provider.TypeKey == providerType)
            .Where(o => maxTotal is null || o.Service.Price!.Total <= maxTotal);
        var ordered = sort == SearchSort.Distance
            ? priced.OrderBy(o => o.Provider.DistanceMeters).ThenBy(o => o.Service.Price!.Total)
            : priced.OrderBy(o => o.Service.Price!.Total).ThenBy(o => o.Provider.DistanceMeters);
        return [.. ordered.ThenBy(o => o.Provider.DisplayName, StringComparer.OrdinalIgnoreCase).ThenBy(o => o.Service.ServiceId)];
    }

    public static IReadOnlyList<SearchOffer> QuoteOnly(IEnumerable<SearchOffer> offers, string? providerType) =>
        [.. offers.Where(o => o.Service.Pricing != OfferPricing.Priced)
            .Where(o => providerType is null || o.Provider.TypeKey == providerType)
            .OrderBy(o => o.Provider.DistanceMeters).ThenBy(o => o.Provider.DisplayName, StringComparer.OrdinalIgnoreCase)];

    /// <summary>One page and the cursor of the next, or null on the last page.</summary>
    public static (IReadOnlyList<T> Items, string? NextCursor) Page<T>(IReadOnlyList<T> all, string? cursor, int size)
    {
        var offset = DecodeCursor(cursor);
        var items = all.Skip(offset).Take(size).ToList();
        var next = offset + items.Count;
        return (items, next < all.Count ? EncodeCursor(next) : null);
    }

    public static string EncodeCursor(int offset) => Base64Url.EncodeToString(Encoding.UTF8.GetBytes($"o:{offset}"));

    /// <summary>The offset a cursor stands for; throws <see cref="FormatException"/> when it is not one of ours.</summary>
    public static int DecodeCursor(string? cursor)
    {
        if (string.IsNullOrEmpty(cursor)) return 0;
        try
        {
            var text = Encoding.UTF8.GetString(Base64Url.DecodeFromChars(cursor));
            if (text.StartsWith("o:", StringComparison.Ordinal) && int.TryParse(text.AsSpan(2), out var offset) && offset >= 0) return offset;
        }
        catch (FormatException)
        {
            // fall through to the common error below
        }
        throw new FormatException("Unknown cursor.");
    }
}

public static class TextSearchRules
{
    public const int MinLength = 2;
    public const int MaxLength = 80;

    /// <summary>
    /// Categories whose name or a synonym appears in the text, or the other way round, so
    /// "maid", "house cleaning" and "cleaning in irving" all find Cleaning. Best match first.
    /// </summary>
    public static IReadOnlyList<CategorySummary> MatchCategories(IEnumerable<CategorySummary> categories, string text)
    {
        var query = Normalize(text);
        if (query.Length < MinLength) return [];
        return [.. categories
            .Select(category => (category, score: Score(category, query)))
            .Where(match => match.score > 0)
            .OrderByDescending(match => match.score).ThenBy(match => match.category.Name)
            .Select(match => match.category)];
    }

    private static int Score(CategorySummary category, string query)
    {
        var best = 0;
        foreach (var term in category.Synonyms.Append(category.Name).Select(Normalize).Where(t => t.Length >= MinLength))
        {
            if (term == query) best = Math.Max(best, 3);
            else if (term.StartsWith(query, StringComparison.Ordinal) || ContainsWord(query, term)) best = Math.Max(best, 2);
            else if (term.Contains(query, StringComparison.Ordinal)) best = Math.Max(best, 1);
        }
        return best;
    }

    /// <summary>True when the phrase appears in the text at word boundaries ("car wash near me" contains "car wash").</summary>
    private static bool ContainsWord(string text, string phrase)
    {
        var index = text.IndexOf(phrase, StringComparison.Ordinal);
        while (index >= 0)
        {
            var startsClean = index == 0 || text[index - 1] == ' ';
            var end = index + phrase.Length;
            if (startsClean && (end == text.Length || text[end] == ' ')) return true;
            index = text.IndexOf(phrase, index + 1, StringComparison.Ordinal);
        }
        return false;
    }

    public static string Normalize(string text) =>
        string.Join(' ', text.ToLowerInvariant().Split([' ', '\t', ',', '.', '-', '/'], StringSplitOptions.RemoveEmptyEntries));
}
