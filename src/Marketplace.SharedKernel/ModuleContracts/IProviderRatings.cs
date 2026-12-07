namespace Marketplace.SharedKernel.ModuleContracts;

/// <param name="Average">Average of published review ratings (1 to 5) to one decimal; null without reviews.</param>
public sealed record ProviderRating(decimal? Average, int Count);

/// <summary>Implemented by the Reviews module; lets other modules show how providers are rated.</summary>
public interface IProviderRatings
{
    /// <summary>Ratings of the given providers. Providers without published reviews are absent.</summary>
    Task<IReadOnlyDictionary<Guid, ProviderRating>> GetAsync(IReadOnlyCollection<Guid> providerIds, CancellationToken cancellationToken);
}
