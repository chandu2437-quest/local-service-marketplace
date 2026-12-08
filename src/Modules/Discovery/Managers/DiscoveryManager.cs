using System.Text.Json;
using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.Modules.Catalog.Managers;
using Marketplace.Modules.Discovery.BusinessObjects;
using Marketplace.Modules.Discovery.Configuration;
using Marketplace.Modules.Discovery.ExternalServices;
using Marketplace.Modules.Pricing.BusinessObjects;
using Marketplace.Modules.Pricing.Managers;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Discovery.Managers;

public sealed record ServiceSearchQuery(
    string? CategorySlug, string? Location, IReadOnlyDictionary<string, JsonElement>? Scope, string? ProviderType,
    long? MaxTotal, SearchSort Sort, bool IncludeNearby, string? Cursor, int? Limit);

/// <summary>
/// What guests and consumers use to find, compare and price services near a place. Every
/// total comes from the Catalog's offer manager (and so from the one pricing engine).
/// </summary>
public interface IDiscoveryManager
{
    /// <summary>A postal code or city the marketplace knows; a validation error on <c>location</c> otherwise.</summary>
    Task<PlaceRef> ResolvePlaceAsync(string? location, CancellationToken cancellationToken);
    Task<ServiceSearchResult> SearchServicesAsync(ServiceSearchQuery query, CancellationToken cancellationToken);
    /// <summary>Up to the configured number of services of one category, priced for the same scope.</summary>
    Task<ComparisonResult> CompareAsync(IReadOnlyList<Guid> serviceIds, string? location,
        IReadOnlyDictionary<string, JsonElement>? scope, CancellationToken cancellationToken);
    /// <summary>Categories (by name or synonym) and providers (by name) matching free text.</summary>
    Task<TextSearchResult> SearchTextAsync(string? text, CancellationToken cancellationToken);
    /// <summary>One service priced for a scope and add-ons at a place, without saving anything.</summary>
    Task<ComparisonResult> PriceServiceAsync(Guid serviceId, string? location, IReadOnlyDictionary<string, JsonElement>? inputs,
        IReadOnlyCollection<string>? addOns, CancellationToken cancellationToken);
    /// <summary>Prices the service and freezes the result as a quote.</summary>
    Task<QuoteView> CreateQuoteAsync(Guid serviceId, string? location, IReadOnlyDictionary<string, JsonElement>? inputs,
        IReadOnlyCollection<string>? addOns, CancellationToken cancellationToken);
    Task<QuoteView> GetQuoteAsync(Guid quoteId, CancellationToken cancellationToken);
    /// <summary>Deals in force at providers that serve the place, soonest to end first. Empty while deals are switched off.</summary>
    Task<LocalDeals> ListDealsAsync(string? location, CancellationToken cancellationToken);
    /// <summary>
    /// Businesses of one kind near a place that have not joined, from the outside source. Fetched now and
    /// never stored. Empty (with no source) while switched off or when the source cannot be reached.
    /// </summary>
    Task<OutsideListings> ListOutsideAsync(string? categorySlug, string? location, CancellationToken cancellationToken);
}

/// <summary>A deal with the provider that offers it.</summary>
public sealed record LocalDeal(PublicDeal Deal, NearbyProvider Provider);

public sealed record LocalDeals(PlaceRef Place, IReadOnlyList<LocalDeal> Deals);

/// <summary>A quote with what is true about it right now.</summary>
/// <param name="ProviderSlug">The provider's current storefront address; null when it is no longer public.</param>
public sealed record QuoteView(QuoteSnapshot Quote, string? ProviderSlug, bool IsExpired);

internal sealed class DiscoveryManager(
    IServiceOfferManager offers, ICatalogManager catalog, IProviderLocator locator, IProviderDirectory providers,
    IPricingManager pricing, IQuoteManager quotes, IDealManager deals, IOutsideListingSource outside, IOptions<DiscoveryOptions> options,
    TimeProvider clock, ILogger<DiscoveryManager> logger) : IDiscoveryManager
{
    public async Task<OutsideListings> ListOutsideAsync(string? categorySlug, string? location, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(categorySlug)) throw Errors.Invalid("category", "Choose a service.");
        var place = await ResolvePlaceAsync(location, cancellationToken);
        var category = (await catalog.GetCategoryAsync(categorySlug, cancellationToken)).Category;
        if (category.Status == CategoryStatus.Hidden || options.Value.OutsideListingsProvider == OutsideListingRules.None)
            return new OutsideListings(place, null, []);
        try
        {
            var max = options.Value.OutsideListingsMax;
            var found = await outside.SearchAsync(new OutsideListingQuery(category.Name, place, max), cancellationToken);
            return new OutsideListings(place, outside.Info, OutsideListingRules.Clean(found, max));
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidOperationException
                                          && !cancellationToken.IsCancellationRequested)
        {
            // The platform's own results must never fail because an outside service did. The message may
            // quote the service's reply, so only the kind of failure is logged.
            logger.LogWarning("Outside listings from {Source} failed: {Failure}", outside.Info.Key, exception.GetType().Name);
            return new OutsideListings(place, null, []);
        }
    }

    public async Task<LocalDeals> ListDealsAsync(string? location, CancellationToken cancellationToken)
    {
        var place = await ResolvePlaceAsync(location, cancellationToken);
        var serving = (await locator.ListServingAsync(place, 0, cancellationToken)).ToDictionary(p => p.Id);
        var live = await deals.ListLiveAsync([.. serving.Keys], cancellationToken);
        return new LocalDeals(place, [.. live.Select(deal => new LocalDeal(deal, serving[deal.ProviderId]))]);
    }

    private int NearbyExtraMeters => options.Value.NearbyExtraKm * 1000;

    public async Task<PlaceRef> ResolvePlaceAsync(string? location, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(location)) throw Errors.Invalid("location", "Enter a ZIP code or city.");
        return await locator.FindPlaceAsync(location, cancellationToken)
               ?? throw Errors.Invalid("location", "We don't recognise that ZIP code or city yet.");
    }

    public async Task<ServiceSearchResult> SearchServicesAsync(ServiceSearchQuery query, CancellationToken cancellationToken)
    {
        var errors = new ValidationErrors();
        if (string.IsNullOrWhiteSpace(query.CategorySlug)) errors.Add("category", "Choose a service.");
        if (query.MaxTotal is < 0) errors.Add("maxTotal", "Must be zero or more.");
        if (!Enum.IsDefined(query.Sort)) errors.Add("sort", "Unknown sort order.");
        var offset = 0;
        try
        {
            offset = SearchRules.DecodeCursor(query.Cursor);
        }
        catch (FormatException)
        {
            errors.Add("cursor", "Unknown cursor. Start the search again.");
        }
        errors.ThrowIfAny();
        var place = await ResolvePlaceAsync(query.Location, cancellationToken);

        // Everyone within reach, including just outside their stated area, so the result can
        // say how many more a wider search would find.
        var nearby = await locator.ListServingAsync(place, NearbyExtraMeters, cancellationToken);
        var priced = await offers.PriceCategoryAsync(query.CategorySlug!, query.Scope, [.. nearby.Select(p => p.Id)], cancellationToken);
        var byId = nearby.ToDictionary(p => p.Id);
        var all = priced.Offers.Select(offer => new SearchOffer(offer, byId[offer.ProviderId])).ToList();
        var eligible = all.Where(o => query.IncludeNearby || o.Provider.InsideServiceArea).ToList();

        var providerType = string.IsNullOrWhiteSpace(query.ProviderType) ? null : query.ProviderType;
        var exact = SearchRules.FilterAndSort(eligible, providerType, query.MaxTotal, query.Sort);
        var size = Math.Clamp(query.Limit ?? options.Value.PageSize, 1, options.Value.MaxPageSize);
        var (items, next) = SearchRules.Page(exact, offset == 0 ? null : query.Cursor, size);

        return new ServiceSearchResult(priced.Scope, place, pricing.Currency, items, exact.Count, next,
            SearchRules.QuoteOnly(eligible, providerType), query.IncludeNearby,
            all.Count(o => !o.Provider.InsideServiceArea));
    }

    public async Task<ComparisonResult> CompareAsync(IReadOnlyList<Guid> serviceIds, string? location,
        IReadOnlyDictionary<string, JsonElement>? scope, CancellationToken cancellationToken)
    {
        var ids = serviceIds.Distinct().ToList();
        if (ids.Count == 0) throw Errors.Invalid("serviceIds", "Choose at least one service to compare.");
        if (ids.Count > options.Value.MaxCompare)
            throw Errors.Invalid("serviceIds", $"Compare at most {options.Value.MaxCompare} services at a time.");
        var place = await ResolvePlaceAsync(location, cancellationToken);

        var priced = await offers.PriceServicesAsync(ids, scope, cancellationToken);
        return new ComparisonResult(priced.Scope, place, pricing.Currency, await WithProvidersAsync(priced.Offers, place, cancellationToken));
    }

    public async Task<TextSearchResult> SearchTextAsync(string? text, CancellationToken cancellationToken)
    {
        var query = (text ?? "").Trim();
        if (query.Length < TextSearchRules.MinLength) throw Errors.Invalid("q", $"Type at least {TextSearchRules.MinLength} characters.");
        if (query.Length > TextSearchRules.MaxLength) throw Errors.Invalid("q", $"Use {TextSearchRules.MaxLength} characters or fewer.");

        var categories = TextSearchRules.MatchCategories(await catalog.ListCategoriesAsync(cancellationToken), query)
            .Where(c => c.Status != CategoryStatus.Hidden)
            .Select(c => new CategoryMatch(c.Slug, c.Name, c.Description, c.Status, c.ActiveProviderCount)).ToList();
        return new TextSearchResult(categories, await locator.SearchByNameAsync(query, 10, cancellationToken));
    }

    public async Task<ComparisonResult> PriceServiceAsync(Guid serviceId, string? location, IReadOnlyDictionary<string, JsonElement>? inputs,
        IReadOnlyCollection<string>? addOns, CancellationToken cancellationToken)
    {
        var place = await ResolvePlaceAsync(location, cancellationToken);
        var priced = await offers.PriceServiceAsync(serviceId, inputs, addOns, cancellationToken);
        return new ComparisonResult(priced.Scope, place, pricing.Currency, await WithProvidersAsync(priced.Offers, place, cancellationToken));
    }

    public async Task<QuoteView> CreateQuoteAsync(Guid serviceId, string? location, IReadOnlyDictionary<string, JsonElement>? inputs,
        IReadOnlyCollection<string>? addOns, CancellationToken cancellationToken)
    {
        var result = await PriceServiceAsync(serviceId, location, inputs, addOns, cancellationToken);
        var offer = result.Offers[0];
        if (offer.Service.Pricing != OfferPricing.Priced || offer.Service.Price is null || offer.Service.PriceVersionId is null)
            throw Errors.Conflict("This service is priced by quote from the provider, so there is no instant price to save.");
        if (!offer.Provider.InsideServiceArea)
            throw Errors.Invalid("location",
                $"{offer.Provider.DisplayName} does not usually travel to {result.Place.City} {result.Place.PostalCode}.");

        var quote = await quotes.CreateAsync(new NewQuote(
            offer.Service.ServiceId, offer.Provider.Id, result.Scope.CategoryId, offer.Service.PriceVersionId.Value, offer.Service.PriceVersion,
            offer.Service.Name, offer.Provider.DisplayName, result.Scope.CategoryName, offer.Service.DurationMinutes,
            [.. result.Scope.Answers.Select(a => new QuoteScopeLine(a.Key, a.Label, a.Value, a.DisplayValue))],
            result.Scope.Values, offer.Service.SelectedAddOns, offer.Service.Price,
            result.Place.PostalCode, result.Place.City, result.Place.Region), cancellationToken);
        return new QuoteView(quote, offer.Provider.Slug, IsExpired: false);
    }

    public async Task<QuoteView> GetQuoteAsync(Guid quoteId, CancellationToken cancellationToken)
    {
        var quote = await quotes.GetAsync(quoteId, cancellationToken);
        var provider = await providers.FindAsync(quote.ProviderId, cancellationToken);
        return new QuoteView(quote, provider is { IsActive: true } ? provider.Slug : null, quote.IsExpiredAt(clock.GetUtcNow()));
    }

    /// <summary>
    /// Pairs offers with their providers as seen from the place. A provider that is not
    /// publicly visible, or too far away even for "nearby", makes the request invalid.
    /// </summary>
    private async Task<IReadOnlyList<SearchOffer>> WithProvidersAsync(IReadOnlyList<ServiceOffer> priced, PlaceRef place, CancellationToken cancellationToken)
    {
        var nearby = (await locator.ListServingAsync(place, NearbyExtraMeters, cancellationToken)).ToDictionary(p => p.Id);
        if (priced.FirstOrDefault(o => !nearby.ContainsKey(o.ProviderId)) is { } unreachable)
            throw Errors.Invalid("location", $"'{unreachable.Name}' is not offered near {place.City} {place.PostalCode}.");
        return [.. priced.Select(offer => new SearchOffer(offer, nearby[offer.ProviderId]))];
    }
}
