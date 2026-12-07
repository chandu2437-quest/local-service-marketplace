using Marketplace.Modules.Catalog.DataObjects;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Modules.Catalog.DataAccess;

public interface IDealStore
{
    Task<Deal?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Deal>> ListByProviderAsync(Guid providerId, int limit, CancellationToken cancellationToken);
    /// <summary>Deals of a service that were never marked as ended. Tracked.</summary>
    Task<IReadOnlyList<Deal>> ListOpenForServiceAsync(Guid serviceId, CancellationToken cancellationToken);
    /// <summary>Deals in force now for any of the given services.</summary>
    Task<IReadOnlyList<Deal>> ListLiveForServicesAsync(IReadOnlyCollection<Guid> serviceIds, DateTimeOffset now, CancellationToken cancellationToken);
    /// <summary>Deals in force now of any of the given providers, ending soonest first.</summary>
    Task<IReadOnlyList<Deal>> ListLiveForProvidersAsync(IReadOnlyCollection<Guid> providerIds, DateTimeOffset now, int limit, CancellationToken cancellationToken);
    void Add(Deal deal);
    /// <summary>Saves; false when the service got another deal meanwhile.</summary>
    Task<bool> TrySaveAsync(CancellationToken cancellationToken);
}

internal sealed class DealStore(IMarketplaceDb db) : IDealStore
{
    public Task<Deal?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Deal>().FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Deal>> ListByProviderAsync(Guid providerId, int limit, CancellationToken cancellationToken) =>
        await db.Set<Deal>().AsNoTracking().Where(d => d.ProviderId == providerId)
            .OrderByDescending(d => d.CreatedAtUtc).Take(limit).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Deal>> ListOpenForServiceAsync(Guid serviceId, CancellationToken cancellationToken) =>
        await db.Set<Deal>().Where(d => d.ServiceId == serviceId && d.EndedAtUtc == null).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Deal>> ListLiveForServicesAsync(IReadOnlyCollection<Guid> serviceIds, DateTimeOffset now, CancellationToken cancellationToken) =>
        serviceIds.Count == 0 ? [] : await Live(now).Where(d => serviceIds.Contains(d.ServiceId)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Deal>> ListLiveForProvidersAsync(IReadOnlyCollection<Guid> providerIds, DateTimeOffset now, int limit, CancellationToken cancellationToken) =>
        providerIds.Count == 0 ? [] : await Live(now).Where(d => providerIds.Contains(d.ProviderId)).OrderBy(d => d.EndsAtUtc).Take(limit).ToListAsync(cancellationToken);

    public void Add(Deal deal) => db.Set<Deal>().Add(deal);

    public async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (db.IsUniqueViolation(exception))
        {
            return false;
        }
    }

    private IQueryable<Deal> Live(DateTimeOffset now) =>
        db.Set<Deal>().AsNoTracking().Where(d => d.EndedAtUtc == null && d.StartsAtUtc <= now && d.EndsAtUtc > now);
}
