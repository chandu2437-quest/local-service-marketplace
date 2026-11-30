using Marketplace.Modules.Providers.BusinessObjects;
using Marketplace.Modules.Providers.DataObjects;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Modules.Providers.DataAccess;

public interface IProviderStore
{
    Task<IReadOnlyList<ProviderType>> ListTypesAsync(CancellationToken cancellationToken);
    Task<ProviderType?> FindTypeAsync(string key, CancellationToken cancellationToken);
    Task<ProviderPublicProfile?> FindPublicProfileAsync(string slug, CancellationToken cancellationToken);
    Task<Provider?> FindAsync(Guid id, CancellationToken cancellationToken);
    /// <param name="tracked">True when the row will be changed and saved.</param>
    Task<ProviderVerification?> FindVerificationAsync(Guid providerId, CancellationToken cancellationToken, bool tracked = false);
    Task<ProviderLocation?> FindPrimaryLocationAsync(Guid providerId, CancellationToken cancellationToken);
    void AddLocation(ProviderLocation location);
    Task<Provider?> FindBySlugAsync(string slug, CancellationToken cancellationToken);
    /// <summary>The provider that used this storefront address before, if any.</summary>
    Task<ProviderSlugHistory?> FindSlugHistoryAsync(string slug, CancellationToken cancellationToken);
    void AddSlugHistory(ProviderSlugHistory history);
    void RemoveSlugHistory(ProviderSlugHistory history);
    Task<IReadOnlySet<Guid>> FilterActiveAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
    Task<IReadOnlyList<Provider>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
    Task<IReadOnlyList<ProviderAdminSummary>> ListForAdminAsync(ProviderStatus? status, string? search, int limit, CancellationToken cancellationToken);
    Task<bool> SlugExistsAsync(string slug, CancellationToken cancellationToken);
    void Add(Provider provider, ProviderVerification verification, Membership ownerMembership);
    void SetOriginalRowVersion(Provider provider, byte[] rowVersion);

    Task<IReadOnlyDictionary<Guid, ProviderRole>> GetMembershipsOfUserAsync(Guid userId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Membership>> ListMembershipsAsync(Guid providerId, CancellationToken cancellationToken);
    void AddMembership(Membership membership);
    void RemoveMembership(Membership membership);

    Task SaveAsync(CancellationToken cancellationToken);
}

internal sealed class ProviderStore(IMarketplaceDb db) : IProviderStore
{
    public async Task<IReadOnlyList<ProviderType>> ListTypesAsync(CancellationToken cancellationToken) =>
        await db.Set<ProviderTypeDefinition>().AsNoTracking().OrderBy(t => t.SortOrder)
            .Select(t => new ProviderType(t.Key, t.Name, t.Description, t.MaxMembers)).ToListAsync(cancellationToken);

    public Task<ProviderType?> FindTypeAsync(string key, CancellationToken cancellationToken) =>
        db.Set<ProviderTypeDefinition>().AsNoTracking().Where(t => t.Key == key)
            .Select(t => new ProviderType(t.Key, t.Name, t.Description, t.MaxMembers)).FirstOrDefaultAsync(cancellationToken);

    public async Task<ProviderPublicProfile?> FindPublicProfileAsync(string slug, CancellationToken cancellationToken)
    {
        // Public read model: only active providers, only public columns.
        var row = await (
            from provider in db.Set<Provider>().AsNoTracking()
            join type in db.Set<ProviderTypeDefinition>() on provider.TypeKey equals type.Key
            where provider.Slug == slug && provider.Status == ProviderStatus.Active
            select new { provider.Id, provider.Slug, provider.DisplayName, provider.About, provider.TypeKey, TypeName = type.Name }
        ).FirstOrDefaultAsync(cancellationToken);
        if (row is null)
        {
            // An old storefront address: answer with the provider's current profile so links keep working.
            var current = await (
                from history in db.Set<ProviderSlugHistory>()
                join provider in db.Set<Provider>() on history.ProviderId equals provider.Id
                where history.Slug == slug && provider.Status == ProviderStatus.Active
                select provider.Slug).FirstOrDefaultAsync(cancellationToken);
            return current is null ? null : await FindPublicProfileAsync(current, cancellationToken);
        }

        // Only the approved flag crosses the privacy boundary, never the verification details.
        var isVerified = await db.Set<ProviderVerification>().IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(v => v.ProviderId == row.Id && v.Status == VerificationStatus.Approved, cancellationToken);

        var areas = await db.Set<ProviderLocation>().AsNoTracking()
            .Where(l => l.ProviderId == row.Id).OrderByDescending(l => l.IsPrimary)
            .Select(l => new ServiceArea(l.City, l.Region, l.PostalCode, l.CountryCode, l.ServiceRadiusMeters))
            .ToListAsync(cancellationToken);

        return new ProviderPublicProfile(row.Id, row.Slug, row.DisplayName, row.About, row.TypeKey, row.TypeName, isVerified, areas);
    }

    public Task<Provider?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Provider>().FirstOrDefaultAsync(p => p.Id == id, cancellationToken);

    public Task<ProviderVerification?> FindVerificationAsync(Guid providerId, CancellationToken cancellationToken, bool tracked = false)
    {
        var query = db.Set<ProviderVerification>().Where(v => v.ProviderId == providerId);
        return (tracked ? query : query.AsNoTracking()).FirstOrDefaultAsync(cancellationToken);
    }

    public Task<ProviderLocation?> FindPrimaryLocationAsync(Guid providerId, CancellationToken cancellationToken) =>
        db.Set<ProviderLocation>().Where(l => l.ProviderId == providerId).OrderByDescending(l => l.IsPrimary).FirstOrDefaultAsync(cancellationToken);

    public void AddLocation(ProviderLocation location) => db.Set<ProviderLocation>().Add(location);

    public Task<Provider?> FindBySlugAsync(string slug, CancellationToken cancellationToken) =>
        db.Set<Provider>().AsNoTracking().FirstOrDefaultAsync(p => p.Slug == slug, cancellationToken);

    public Task<ProviderSlugHistory?> FindSlugHistoryAsync(string slug, CancellationToken cancellationToken) =>
        db.Set<ProviderSlugHistory>().FirstOrDefaultAsync(h => h.Slug == slug, cancellationToken);

    public void AddSlugHistory(ProviderSlugHistory history) => db.Set<ProviderSlugHistory>().Add(history);

    public void RemoveSlugHistory(ProviderSlugHistory history) => db.Set<ProviderSlugHistory>().Remove(history);

    public async Task<IReadOnlySet<Guid>> FilterActiveAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        (await db.Set<Provider>().Where(p => ids.Contains(p.Id) && p.Status == ProviderStatus.Active)
            .Select(p => p.Id).ToListAsync(cancellationToken)).ToHashSet();

    public async Task<IReadOnlyList<Provider>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        await db.Set<Provider>().AsNoTracking().Where(p => ids.Contains(p.Id)).OrderBy(p => p.DisplayName).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ProviderAdminSummary>> ListForAdminAsync(ProviderStatus? status, string? search, int limit, CancellationToken cancellationToken)
    {
        var term = string.IsNullOrWhiteSpace(search) ? null : search.Trim();
        var query =
            from provider in db.Set<Provider>().AsNoTracking()
            join verification in db.Set<ProviderVerification>() on provider.Id equals verification.ProviderId
            where (status == null || provider.Status == status)
                  && (term == null || provider.DisplayName.Contains(term) || provider.Slug.Contains(term))
            orderby provider.CreatedAtUtc descending
            select new ProviderAdminSummary(provider.Id, provider.Slug, provider.DisplayName, provider.TypeKey,
                provider.Status, verification.Status, provider.CreatedAtUtc);
        return await query.Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<bool> SlugExistsAsync(string slug, CancellationToken cancellationToken) =>
        await db.Set<Provider>().AnyAsync(p => p.Slug == slug, cancellationToken)
        || await db.Set<ProviderSlugHistory>().AnyAsync(h => h.Slug == slug, cancellationToken);

    public void Add(Provider provider, ProviderVerification verification, Membership ownerMembership)
    {
        db.Set<Provider>().Add(provider);
        db.Set<ProviderVerification>().Add(verification);
        db.Set<Membership>().Add(ownerMembership);
    }

    public void SetOriginalRowVersion(Provider provider, byte[] rowVersion) =>
        db.Set<Provider>().Entry(provider).Property(p => p.RowVersion).OriginalValue = rowVersion;

    public async Task<IReadOnlyDictionary<Guid, ProviderRole>> GetMembershipsOfUserAsync(Guid userId, CancellationToken cancellationToken) =>
        // Trusted lookup used to build the actor, so it must see past the tenant filter.
        await db.Set<Membership>().IgnoreQueryFilters().AsNoTracking()
            .Where(m => m.UserId == userId).ToDictionaryAsync(m => m.ProviderId, m => m.Role, cancellationToken);

    public async Task<IReadOnlyList<Membership>> ListMembershipsAsync(Guid providerId, CancellationToken cancellationToken) =>
        await db.Set<Membership>().Where(m => m.ProviderId == providerId).OrderBy(m => m.CreatedAtUtc).ToListAsync(cancellationToken);

    public void AddMembership(Membership membership) => db.Set<Membership>().Add(membership);

    public void RemoveMembership(Membership membership) => db.Set<Membership>().Remove(membership);

    public Task SaveAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
