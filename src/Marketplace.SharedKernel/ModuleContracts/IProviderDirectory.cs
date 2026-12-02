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
}

/// <summary>Implemented by the Catalog module; lets Providers check a provider's service menu.</summary>
public interface IServiceCatalog
{
    Task<int> CountPublishedServicesAsync(Guid providerId, CancellationToken cancellationToken);
}
