using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace Marketplace.SharedKernel.Data;

/// <summary>
/// The single unit of work shared by all modules. Modules only touch their own entity sets;
/// cross-module access goes through the owning module's public contracts.
/// </summary>
public interface IMarketplaceDb
{
    DbSet<TEntity> Set<TEntity>() where TEntity : class;
    DatabaseFacade Database { get; }
    Task<int> SaveChangesAsync(CancellationToken cancellationToken = default);
    /// <summary>True when a save failed on a unique index or constraint (someone else got there first).</summary>
    bool IsUniqueViolation(DbUpdateException exception);
}
