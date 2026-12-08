using System.Text.Json;
using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.Modules.Catalog.Contracts;

namespace Marketplace.Modules.Discovery.Contracts;

/// <summary>An approximate place: postal code level, never an address.</summary>
public sealed record PlaceResponse(string City, string Region, string PostalCode);

public sealed record ScopeAnswerResponse(string Key, string Label, string Value, string DisplayValue);

/// <summary>The category and the answers every offer in the response was priced for.</summary>
public sealed record OfferScopeResponse(string CategorySlug, string CategoryName, int SchemaVersion, IReadOnlyList<ScopeAnswerResponse> Answers);

/// <param name="DistanceMeters">From the place to the centre of the provider's service area.</param>
/// <param name="InsideServiceArea">False when the place is just beyond the provider's stated radius.</param>
public sealed record OfferProviderResponse(
    Guid Id, string Slug, string DisplayName, string TypeKey, string TypeName, bool IsVerified,
    string City, string Region, int DistanceMeters, bool InsideServiceArea);

/// <param name="Price">Present only when <c>Pricing</c> is <c>Priced</c>. Amounts are integer minor units.</param>
public sealed record ServiceOfferResponse(
    Guid ServiceId, string Name, string Description, int DurationMinutes, OfferPricing Pricing, PriceBreakdownResponse? Price,
    int PriceVersion, IReadOnlyList<PublicAddOnResponse> AddOns, IReadOnlyList<string> SelectedAddOns, OfferProviderResponse Provider);

/// <param name="Priced">Exact totals for the scope, in the requested order.</param>
/// <param name="QuoteRequired">Listings that cannot be priced for this scope up front; never mixed into the price order.</param>
/// <param name="NearbyOutsideAreaCount">Offers from providers whose usual area ends just short of the place.</param>
public sealed record ServiceSearchResponse(
    OfferScopeResponse Scope, PlaceResponse Place, string Currency,
    IReadOnlyList<ServiceOfferResponse> Priced, int TotalPriced, string? NextCursor,
    IReadOnlyList<ServiceOfferResponse> QuoteRequired, bool IncludesNearby, int NearbyOutsideAreaCount);

public sealed record ServiceComparisonResponse(
    OfferScopeResponse Scope, PlaceResponse Place, string Currency, IReadOnlyList<ServiceOfferResponse> Offers);

public sealed record CategoryMatchResponse(string Slug, string Name, string Description, CategoryStatus Status, int ActiveProviderCount);

public sealed record ProviderMatchResponse(string Slug, string DisplayName, string TypeName, string? City, string? Region);

public sealed record TextSearchResponse(IReadOnlyList<CategoryMatchResponse> Categories, IReadOnlyList<ProviderMatchResponse> Providers);

/// <param name="Location">A postal code or city.</param>
/// <param name="Inputs">Answers to the service's questions, by field key.</param>
/// <param name="AddOns">Keys of the chosen add-ons.</param>
public sealed record ServicePriceRequest(string? Location, IReadOnlyDictionary<string, JsonElement>? Inputs, IReadOnlyList<string>? AddOns);

public sealed record ServicePriceResponse(OfferScopeResponse Scope, PlaceResponse Place, string Currency, ServiceOfferResponse Offer);

public sealed record CreateQuoteRequest(Guid ServiceId, string? Location, IReadOnlyDictionary<string, JsonElement>? Inputs, IReadOnlyList<string>? AddOns);

/// <summary>A frozen price. Amounts are integer minor units in <c>Currency</c>.</summary>
/// <param name="TaxAmount">Null until tax can be calculated at checkout.</param>
/// <param name="ProviderSlug">Null when the provider is no longer publicly listed.</param>
/// <param name="FromOffer">True when the price was agreed in a provider's offer on a request, not worked out from price rules.</param>
public sealed record QuoteResponse(
    Guid Id, Guid ServiceId, string ServiceName, string ProviderName, string? ProviderSlug, string CategoryName, int DurationMinutes,
    IReadOnlyList<ScopeAnswerResponse> Scope, IReadOnlyList<string> AddOns, IReadOnlyList<PriceLineResponse> Lines,
    string Currency, long Subtotal, bool MinimumApplied, long? TaxAmount, long Total, int PriceVersion,
    PlaceResponse Place, DateTimeOffset CreatedAtUtc, DateTimeOffset ExpiresAtUtc, bool IsExpired, bool FromOffer);

/// <summary>A deal in force near a place. Amounts are integer minor units.</summary>
/// <param name="FromAmount">The service's lowest price with the deal applied.</param>
public sealed record LocalDealResponse(
    Guid Id, Guid ServiceId, string ServiceName, string CategorySlug, string Title, int PercentOff, DateTimeOffset EndsAtUtc, long? FromAmount, string Currency,
    string ProviderSlug, string ProviderName, bool ProviderIsVerified, string City, string Region);

public sealed record LocalDealsResponse(PlaceResponse Place, IReadOnlyList<LocalDealResponse> Deals);

/// <summary>A business that has not joined, as an outside source describes it. It cannot be booked here.</summary>
/// <param name="SourceUrl">The business on the source's own site.</param>
public sealed record OutsideListingResponse(
    string ExternalId, string Name, string? Address, double? Rating, int? RatingCount, string? Phone, string? WebsiteUrl, string? SourceUrl);

/// <param name="SourceName">Who to credit on screen; null when there is nothing to show.</param>
/// <param name="IsSample">True when the listings are invented samples.</param>
public sealed record OutsideListingsResponse(PlaceResponse Place, string? SourceName, bool IsSample, IReadOnlyList<OutsideListingResponse> Listings);
