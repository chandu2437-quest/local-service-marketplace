namespace Marketplace.Modules.Catalog.BusinessObjects;

public enum CategoryStatus
{
    /// <summary>Open for providers and consumers.</summary>
    Active = 0,
    /// <summary>Shown with a coming-soon label; not bookable.</summary>
    ComingSoon = 1,
    /// <summary>Not shown.</summary>
    Hidden = 2,
}

/// <summary>How a service is priced (fixed, calculated, hourly, quote, ...). Rows are data.</summary>
public sealed record PricingModelInfo(string Key, string Name, string Description, bool RequiresQuote);

public sealed record ServiceSchemaInfo(Guid Id, int Version, string PricingModelKey, InputSchemaDefinition InputSchema, DateTimeOffset PublishedAtUtc);

public sealed record CategorySummary(
    Guid Id, Guid? ParentId, string Slug, string Name, string Description, CategoryStatus Status,
    IReadOnlyList<string> Synonyms, int? CurrentSchemaVersion, string? PricingModelKey)
{
    /// <summary>Publicly visible providers with a published service in this category.</summary>
    public int ActiveProviderCount { get; init; }
}

public sealed record CategoryDetails(CategorySummary Category, ServiceSchemaInfo? CurrentSchema);

public sealed record NewCategory(string? Name, string? Slug, string? Description, Guid? ParentId, CategoryStatus Status,
    IReadOnlyList<string>? Synonyms, int SortOrder);

public sealed record NewServiceSchema(string? PricingModelKey, InputSchemaDefinition? InputSchema);
