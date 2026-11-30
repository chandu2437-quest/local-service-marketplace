using Marketplace.Modules.Catalog.BusinessObjects;

namespace Marketplace.Modules.Catalog.Contracts;

public sealed record PricingModelResponse(string Key, string Name, string Description, bool RequiresQuote);

public sealed record CategoryResponse(
    Guid Id, Guid? ParentId, string Slug, string Name, string Description, CategoryStatus Status,
    IReadOnlyList<string> Synonyms, int? CurrentSchemaVersion, string? PricingModelKey);

public sealed record ServiceSchemaResponse(Guid Id, int Version, string PricingModelKey, InputSchemaDefinition InputSchema, DateTimeOffset PublishedAtUtc);

public sealed record CategoryDetailsResponse(CategoryResponse Category, ServiceSchemaResponse? CurrentSchema);

public sealed record CreateCategoryRequest(string? Name, string? Slug, string? Description, Guid? ParentId,
    CategoryStatus Status, IReadOnlyList<string>? Synonyms, int SortOrder);

public sealed record PublishServiceSchemaRequest(string? PricingModelKey, InputSchemaDefinition? InputSchema);
