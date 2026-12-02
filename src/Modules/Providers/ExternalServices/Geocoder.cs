namespace Marketplace.Modules.Providers.ExternalServices;

public sealed record GeoPlace(string City, string Region, string PostalCode, string CountryCode, double Latitude, double Longitude);

/// <summary>
/// Turns a postal code or city name into an approximate place. A real provider (Mapbox or Google Maps,
/// once licensing is confirmed) replaces the sandbox adapter.
/// </summary>
public interface IGeocoder
{
    Task<GeoPlace?> FindPostalCodeAsync(string countryCode, string postalCode, CancellationToken cancellationToken);
    /// <summary>Resolves what a person typed: a postal code, or a city (answered with one of its postal codes).</summary>
    Task<GeoPlace?> SearchAsync(string countryCode, string text, CancellationToken cancellationToken);
}

/// <summary>
/// Offline stand-in covering the pilot area (Irving and nearby Dallas-Fort Worth ZIP codes).
/// Coordinates are approximate centroids, good enough for radius checks in development.
/// </summary>
internal sealed class SandboxGeocoder : IGeocoder
{
    private static readonly Dictionary<string, GeoPlace> Places = new GeoPlace[]
    {
        new("Irving", "TX", "75038", "US", 32.8672, -96.9903),
        new("Irving", "TX", "75039", "US", 32.8721, -96.9389),
        new("Irving", "TX", "75060", "US", 32.8023, -96.9597),
        new("Irving", "TX", "75061", "US", 32.8266, -96.9634),
        new("Irving", "TX", "75062", "US", 32.8479, -96.9742),
        new("Irving", "TX", "75063", "US", 32.9247, -96.9598),
        new("Coppell", "TX", "75019", "US", 32.9673, -96.9805),
        new("Carrollton", "TX", "75006", "US", 32.9657, -96.8825),
        new("Farmers Branch", "TX", "75234", "US", 32.9243, -96.8939),
        new("Grand Prairie", "TX", "75050", "US", 32.7649, -97.0111),
        new("Dallas", "TX", "75201", "US", 32.7876, -96.7994),
        new("Dallas", "TX", "75204", "US", 32.8038, -96.7851),
        new("Dallas", "TX", "75219", "US", 32.8132, -96.8142),
        new("Dallas", "TX", "75220", "US", 32.8681, -96.8622),
        new("Dallas", "TX", "75229", "US", 32.8958, -96.8588),
        new("Arlington", "TX", "76011", "US", 32.7543, -97.0822),
        new("Grapevine", "TX", "76051", "US", 32.9343, -97.0781),
    }.ToDictionary(place => place.PostalCode);

    public Task<GeoPlace?> FindPostalCodeAsync(string countryCode, string postalCode, CancellationToken cancellationToken) =>
        Task.FromResult(countryCode == "US" ? Places.GetValueOrDefault(postalCode.Trim()) : null);

    public Task<GeoPlace?> SearchAsync(string countryCode, string text, CancellationToken cancellationToken)
    {
        if (countryCode != "US") return Task.FromResult<GeoPlace?>(null);
        var query = text.Trim();
        if (Places.TryGetValue(query, out var byCode)) return Task.FromResult<GeoPlace?>(byCode);
        // "Irving", "irving tx" and "Irving, TX" all name the city.
        var city = query.Split(',')[0].Trim();
        if (city.EndsWith(" TX", StringComparison.OrdinalIgnoreCase)) city = city[..^3].Trim();
        return Task.FromResult(Places.Values.FirstOrDefault(p => p.City.Equals(city, StringComparison.OrdinalIgnoreCase)));
    }
}
