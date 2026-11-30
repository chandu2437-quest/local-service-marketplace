using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Infrastructure.Persistence;

/// <summary>
/// The one database context of the monolith. Each module contributes its own mappings
/// (and its own SQL schema) through <see cref="IModule.ConfigureModel"/>.
/// </summary>
public sealed class MarketplaceDbContext(DbContextOptions<MarketplaceDbContext> options, IEnumerable<IModule> modules)
    : DbContext(options), IMarketplaceDb
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        foreach (var module in modules) module.ConfigureModel(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MarketplaceDbContext).Assembly);
    }
}
