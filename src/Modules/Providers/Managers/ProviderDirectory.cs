using Marketplace.Modules.Providers.BusinessObjects;
using Marketplace.Modules.Providers.DataAccess;
using Marketplace.Modules.Providers.DataObjects;
using Marketplace.Modules.Providers.ExternalServices;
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

    public Task<IReadOnlyDictionary<Guid, IReadOnlyList<Guid>>> ListOwnersAsync(IReadOnlyCollection<Guid> providerIds, CancellationToken cancellationToken) =>
        store.ListOwnersAsync(providerIds, cancellationToken);

    private static ProviderRef? ToRef(Provider? p) =>
        p is null ? null : new ProviderRef(p.Id, p.Slug, p.DisplayName, p.Status == ProviderStatus.Active) { TimeZoneId = p.TimeZoneId };
}

/// <summary>Answers "who works here?" for discovery. Read-only and free of other module dependencies.</summary>
internal sealed class ProviderLocator(IProviderStore store, IGeocoder geocoder) : IProviderLocator
{
    /// <summary>The pilot serves one country; a second one makes this a setting.</summary>
    public const string CountryCode = "US";

    public async Task<PlaceRef?> FindPlaceAsync(string query, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(query) || query.Length > 100) return null;
        var place = await geocoder.SearchAsync(CountryCode, query, cancellationToken);
        return place is null ? null : new PlaceRef(place.City, place.Region, place.PostalCode, place.CountryCode, place.Latitude, place.Longitude);
    }

    public Task<IReadOnlyList<NearbyProvider>> ListServingAsync(PlaceRef place, int extraMeters, CancellationToken cancellationToken) =>
        store.ListServingAsync(place.Latitude, place.Longitude, Math.Max(0, extraMeters), cancellationToken);

    public async Task<IReadOnlyList<ProviderNameMatch>> SearchByNameAsync(string text, int limit, CancellationToken cancellationToken) =>
        string.IsNullOrWhiteSpace(text) ? [] : await store.SearchActiveByNameAsync(text.Trim(), Math.Clamp(limit, 1, 50), cancellationToken);
}
