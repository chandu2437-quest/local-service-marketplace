namespace Marketplace.SharedKernel.Seeding;

/// <summary>
/// A module's seed data. Both methods must be idempotent. They run under the system actor.
/// </summary>
public interface ISeedContributor
{
    /// <summary>Lower runs first. Identity 10, Providers 20, Catalog 30.</summary>
    int Order { get; }
    /// <summary>Data the platform needs in every environment (lookup tables).</summary>
    Task SeedReferenceDataAsync(CancellationToken cancellationToken);
    /// <summary>Fictional sandbox data. Never run against production.</summary>
    Task SeedDemoDataAsync(CancellationToken cancellationToken);
}
