namespace Marketplace.SharedKernel.ModuleContracts;

/// <summary>An approximate place (a postal code area). Never a private address.</summary>
public sealed record PlaceRef(string City, string Region, string PostalCode, string CountryCode, double Latitude, double Longitude);

/// <summary>A publicly visible provider relative to a place.</summary>
/// <param name="DistanceMeters">From the place to the centre of the provider's nearest service area.</param>
/// <param name="InsideServiceArea">False when the place is just beyond the provider's stated radius.</param>
public sealed record NearbyProvider(
    Guid Id, string Slug, string DisplayName, string TypeKey, string TypeName, bool IsVerified,
    string City, string Region, double DistanceMeters, bool InsideServiceArea);

public sealed record ProviderNameMatch(Guid Id, string Slug, string DisplayName, string TypeName, string? City, string? Region);

/// <summary>Implemented by the Providers module; answers "who works here?" for discovery.</summary>
public interface IProviderLocator
{
    /// <summary>Resolves a postal code or a city name; null when the place is unknown.</summary>
    Task<PlaceRef?> FindPlaceAsync(string query, CancellationToken cancellationToken);

    /// <summary>
    /// Active providers whose service area covers the place. With <paramref name="extraMeters"/>
    /// above zero, also those whose area ends up to that far short of it.
    /// </summary>
    Task<IReadOnlyList<NearbyProvider>> ListServingAsync(PlaceRef place, int extraMeters, CancellationToken cancellationToken);

    /// <summary>Active providers whose name contains the text.</summary>
    Task<IReadOnlyList<ProviderNameMatch>> SearchByNameAsync(string text, int limit, CancellationToken cancellationToken);
}
