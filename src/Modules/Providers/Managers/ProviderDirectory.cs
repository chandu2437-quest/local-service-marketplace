using Marketplace.Modules.Providers.BusinessObjects;
using Marketplace.Modules.Providers.DataAccess;
using Marketplace.Modules.Providers.DataObjects;
using Marketplace.SharedKernel.ModuleContracts;

namespace Marketplace.Modules.Providers.Managers;

/// <summary>What other modules may ask about providers. Read-only and free of other module dependencies.</summary>
internal sealed class ProviderDirectory(IProviderStore store) : IProviderDirectory
{
    public async Task<ProviderRef?> FindAsync(Guid providerId, CancellationToken cancellationToken) =>
        ToRef(await store.FindAsync(providerId, cancellationToken));

    public async Task<ProviderRef?> FindBySlugAsync(string slug, CancellationToken cancellationToken)
    {
        var provider = await store.FindBySlugAsync(slug, cancellationToken);
        if (provider is null && await store.FindSlugHistoryAsync(slug, cancellationToken) is { } history)
            provider = await store.FindAsync(history.ProviderId, cancellationToken);
        return ToRef(provider);
    }

    public Task<IReadOnlySet<Guid>> FilterActiveAsync(IReadOnlyCollection<Guid> providerIds, CancellationToken cancellationToken) =>
        store.FilterActiveAsync(providerIds, cancellationToken);

    private static ProviderRef? ToRef(Provider? p) =>
        p is null ? null : new ProviderRef(p.Id, p.Slug, p.DisplayName, p.Status == ProviderStatus.Active);
}
