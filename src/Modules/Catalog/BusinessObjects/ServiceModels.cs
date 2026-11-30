using Marketplace.Modules.Pricing.BusinessObjects;

namespace Marketplace.Modules.Catalog.BusinessObjects;

public enum ServiceStatus
{
    /// <summary>Visible to the provider only.</summary>
    Draft = 0,
    /// <summary>On the storefront (when the provider itself is active).</summary>
    Published = 1,
    /// <summary>Withdrawn; kept for history.</summary>
    Archived = 2,
}

public sealed record ServiceDraft(Guid? CategoryId, string? Name, string? Description, int DurationMinutes, PriceRules? PriceRules);

public sealed record ServiceSummary(
    Guid Id, Guid ProviderId, Guid CategoryId, string CategoryName, string Name, ServiceStatus Status,
    string PricingModelKey, bool RequiresQuote, int DurationMinutes, long? StartingAmount, string Currency);

/// <summary>Everything the provider's service editor needs.</summary>
public sealed record ServiceDetails(
    ServiceSummary Summary, string Description, int SchemaVersion, InputSchemaDefinition InputSchema,
    PriceRules? PriceRules, int PriceVersion, string RowVersion);

/// <summary>A published service as consumers see it on a storefront.</summary>
public sealed record PublicService(
    Guid Id, string CategorySlug, string CategoryName, string Name, string Description, int DurationMinutes,
    string PricingModelKey, bool RequiresQuote, long? StartingAmount, string Currency,
    InputSchemaDefinition InputSchema, IReadOnlyList<PublicAddOn> AddOns);

public sealed record PublicAddOn(string Key, string Label, long Amount);

public static class ServiceRules
{
    public const int MaxNameLength = 100;
    public const int MaxDescriptionLength = 2000;
    public const int MinDurationMinutes = 15;
    public const int MaxDurationMinutes = 24 * 60;
}
