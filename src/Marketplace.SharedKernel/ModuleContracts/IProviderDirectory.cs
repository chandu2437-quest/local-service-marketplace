namespace Marketplace.SharedKernel.ModuleContracts;

public sealed record ProviderRef(Guid Id, string Slug, string DisplayName, bool IsActive)
{
    /// <summary>IANA time zone the provider works in.</summary>
    public string TimeZoneId { get; init; } = "UTC";
}

/// <summary>Implemented by the Providers module; lets other modules resolve and check providers.</summary>
public interface IProviderDirectory
{
    Task<ProviderRef?> FindAsync(Guid providerId, CancellationToken cancellationToken);
    /// <summary>Resolves a current or former storefront slug.</summary>
    Task<ProviderRef?> FindBySlugAsync(string slug, CancellationToken cancellationToken);
    /// <summary>Of the given providers, those that are publicly visible.</summary>
    Task<IReadOnlySet<Guid>> FilterActiveAsync(IReadOnlyCollection<Guid> providerIds, CancellationToken cancellationToken);
    /// <summary>The users who own each of the given providers: the people to tell about its business.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<Guid>>> ListOwnersAsync(IReadOnlyCollection<Guid> providerIds, CancellationToken cancellationToken);
}

/// <summary>A published service of an open category, as other modules may know it.</summary>
public sealed record PublishedServiceRef(Guid Id, Guid ProviderId, Guid CategoryId, string Name, int DurationMinutes);

public sealed record CategoryRef(Guid Id, string Slug, string Name);

/// <summary>Implemented by the Catalog module; lets Providers check a provider's service menu.</summary>
public interface IServiceCatalog
{
    Task<int> CountPublishedServicesAsync(Guid providerId, CancellationToken cancellationToken);
    /// <summary>A category consumers can use now; null when it is unknown, hidden or not open yet.</summary>
    Task<CategoryRef?> FindOpenCategoryAsync(Guid categoryId, CancellationToken cancellationToken);
    /// <summary>Published services of a category offered by the given providers.</summary>
    Task<IReadOnlyList<PublishedServiceRef>> ListPublishedInCategoryAsync(Guid categoryId, IReadOnlyCollection<Guid> providerIds, CancellationToken cancellationToken);
}
