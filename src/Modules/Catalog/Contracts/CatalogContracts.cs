using System.Text.Json;
using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.Modules.Pricing.BusinessObjects;

namespace Marketplace.Modules.Catalog.Contracts;

public sealed record PricingModelResponse(string Key, string Name, string Description, bool RequiresQuote);

public sealed record CategoryResponse(
    Guid Id, Guid? ParentId, string Slug, string Name, string Description, CategoryStatus Status,
    IReadOnlyList<string> Synonyms, int? CurrentSchemaVersion, string? PricingModelKey, int ActiveProviderCount);

public sealed record ServiceSchemaResponse(Guid Id, int Version, string PricingModelKey, InputSchemaDefinition InputSchema, DateTimeOffset PublishedAtUtc);

/// <param name="Currency">The currency services in this category are priced in.</param>
public sealed record CategoryDetailsResponse(CategoryResponse Category, ServiceSchemaResponse? CurrentSchema, string Currency);

public sealed record CreateCategoryRequest(string? Name, string? Slug, string? Description, Guid? ParentId,
    CategoryStatus Status, IReadOnlyList<string>? Synonyms, int SortOrder);

public sealed record PublishServiceSchemaRequest(string? PricingModelKey, InputSchemaDefinition? InputSchema);

// ---- Provider services ---------------------------------------------------------------------

/// <summary>Amounts are integer minor units (cents) in <c>Currency</c>.</summary>
public sealed record ServiceSummaryResponse(
    Guid Id, Guid ProviderId, Guid CategoryId, string CategoryName, string Name, ServiceStatus Status,
    string PricingModelKey, bool RequiresQuote, int DurationMinutes, long? StartingAmount, string Currency);

public sealed record ServiceDetailsResponse(
    ServiceSummaryResponse Summary, string Description, int SchemaVersion, InputSchemaDefinition InputSchema,
    PriceRules? PriceRules, int PriceVersion, string RowVersion);

public sealed record SaveServiceRequest(
    Guid? CategoryId, string? Name, string? Description, int DurationMinutes, PriceRules? PriceRules, string? RowVersion);

public sealed record PricePreviewRequest(IReadOnlyDictionary<string, JsonElement>? Inputs, IReadOnlyList<string>? AddOns);

public sealed record PriceLineResponse(string Code, string Label, long Amount);

public sealed record PriceBreakdownResponse(
    string Currency, IReadOnlyList<PriceLineResponse> Lines, long Subtotal, bool MinimumApplied, long Total);

public sealed record PublicAddOnResponse(string Key, string Label, long Amount);

public sealed record PublicServiceResponse(
    Guid Id, string CategorySlug, string CategoryName, string Name, string Description, int DurationMinutes,
    string PricingModelKey, bool RequiresQuote, long? StartingAmount, string Currency,
    InputSchemaDefinition InputSchema, IReadOnlyList<PublicAddOnResponse> AddOns);

/// <summary>A published service with the storefront it belongs to.</summary>
public sealed record PublicServiceDetailsResponse(PublicServiceResponse Service, string ProviderSlug, string ProviderName);

/// <param name="PercentOff">Whole percent, 5 to 70.</param>
/// <param name="StartsAtUtc">Omit to start now.</param>
public sealed record CreateDealRequest(Guid? ServiceId, string? Title, int PercentOff, DateTimeOffset? StartsAtUtc, DateTimeOffset? EndsAtUtc);

public sealed record DealResponse(
    Guid Id, Guid ProviderId, Guid ServiceId, string ServiceName, string Title, int PercentOff,
    DateTimeOffset StartsAtUtc, DateTimeOffset EndsAtUtc, DealState State);

/// <summary>A deal in force. Amounts are integer minor units.</summary>
/// <param name="FromAmount">The service's lowest price with the deal applied.</param>
public sealed record PublicDealResponse(
    Guid Id, Guid ServiceId, string ServiceName, string CategorySlug, string Title, int PercentOff, DateTimeOffset EndsAtUtc, long? FromAmount, string Currency);
