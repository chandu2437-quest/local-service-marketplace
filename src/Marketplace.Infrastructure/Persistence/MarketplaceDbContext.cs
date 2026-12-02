using System.Reflection;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Infrastructure.Persistence;

/// <summary>
/// The one database context of the monolith. Each module contributes its own mappings
/// (and its own SQL schema) through <see cref="IModule.ConfigureModel"/>.
/// Tenant isolation is enforced here, independent of what managers check:
/// <list type="bullet">
/// <item>reads of <see cref="ITenantPrivate"/> rows are filtered to the actor's providers;</item>
/// <item>writes of <see cref="ITenantScoped"/> and <see cref="ITenantRoot"/> rows for another provider throw.</item>
/// </list>
/// </summary>
public sealed class MarketplaceDbContext(
    DbContextOptions<MarketplaceDbContext> options, IEnumerable<IModule> modules, ICurrentActor actor)
    : DbContext(options), IMarketplaceDb
{
    // Referenced by the global query filters; EF evaluates them per query for this instance.
    private bool TenantReadAll => actor.CanReadAllTenants;
    private Guid[] TenantIds => [.. actor.Memberships.Keys];

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        foreach (var module in modules) module.ConfigureModel(modelBuilder);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(MarketplaceDbContext).Assembly);
        CrossModuleRelationships.Apply(modelBuilder);

        var applyFilter = typeof(MarketplaceDbContext)
            .GetMethod(nameof(ApplyTenantFilter), BindingFlags.Instance | BindingFlags.NonPublic)!;
        foreach (var entityType in modelBuilder.Model.GetEntityTypes()
                     .Where(t => typeof(ITenantPrivate).IsAssignableFrom(t.ClrType)).ToList())
            applyFilter.MakeGenericMethod(entityType.ClrType).Invoke(this, [modelBuilder]);
    }

    private void ApplyTenantFilter<TEntity>(ModelBuilder modelBuilder) where TEntity : class, ITenantPrivate =>
        modelBuilder.Entity<TEntity>().HasQueryFilter(e => TenantReadAll || TenantIds.Contains(e.ProviderId));

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        EnforceTenantWrites();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        EnforceTenantWrites();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
    }

    public bool IsUniqueViolation(DbUpdateException exception) => SqlErrors.IsUniqueViolation(exception);

    private void EnforceTenantWrites()
    {
        if (actor.CanWriteAllTenants) return;

        var changed = ChangeTracker.Entries()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Deleted)
            .ToList();

        // A provider created in this unit of work may receive its first rows (owner membership).
        var newTenants = changed
            .Where(e => e is { State: EntityState.Added, Entity: ITenantRoot })
            .Select(e => ((ITenantRoot)e.Entity).Id)
            .ToHashSet();

        bool MayWrite(Guid providerId) => actor.Memberships.ContainsKey(providerId) || newTenants.Contains(providerId);

        foreach (var entry in changed)
        {
            switch (entry.Entity)
            {
                case ITenantRoot root when entry.State != EntityState.Added:
                    if (!MayWrite(root.Id)) throw new TenantIsolationException(entry.Metadata.ClrType.Name, root.Id);
                    break;

                case ITenantScoped scoped:
                    if (!MayWrite(scoped.ProviderId))
                        throw new TenantIsolationException(entry.Metadata.ClrType.Name, scoped.ProviderId);
                    // A row may not be moved out of (or into) a tenant the actor does not belong to.
                    if (entry.State != EntityState.Added)
                    {
                        var original = (Guid)entry.OriginalValues[nameof(ITenantScoped.ProviderId)]!;
                        if (!MayWrite(original)) throw new TenantIsolationException(entry.Metadata.ClrType.Name, original);
                    }
                    break;
            }
        }
    }
}
