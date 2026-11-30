using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.Modules.Catalog.DataObjects;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Modules.Catalog.DataAccess;

/// <summary>A service row joined with the catalog data needed to describe and price it.</summary>
public sealed record ServiceRecord(
    Service Service, string CategorySlug, string CategoryName, CategoryStatus CategoryStatus,
    int SchemaVersion, string InputSchemaJson, string PricingModelKey, bool RequiresQuote, string? RulesJson);

public interface IServiceStore
{
    Task<IReadOnlyList<ServiceRecord>> ListByProviderAsync(Guid providerId, bool publishedOnly, CancellationToken cancellationToken);
    /// <param name="tracked">True when the service row will be changed and saved.</param>
    Task<ServiceRecord?> FindAsync(Guid serviceId, bool tracked, CancellationToken cancellationToken);
    Task<int> CountPublishedAsync(Guid providerId, CancellationToken cancellationToken);
    /// <summary>Provider ids with at least one published service, per category.</summary>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<Guid>>> PublishedProvidersByCategoryAsync(CancellationToken cancellationToken);
    void Add(Service service);
    void Add(ServicePriceVersion version);
    void SetOriginalRowVersion(Service service, byte[] rowVersion);
    Task SaveAsync(CancellationToken cancellationToken);
}

internal sealed class ServiceStore(IMarketplaceDb db) : IServiceStore
{
    private IQueryable<ServiceRecord> Records(IQueryable<Service> services) =>
        from service in services
        join category in db.Set<Category>() on service.CategoryId equals category.Id
        join schema in db.Set<ServiceSchema>() on service.SchemaId equals schema.Id
        join model in db.Set<PricingModel>() on schema.PricingModelKey equals model.Key
        select new ServiceRecord(service, category.Slug, category.Name, category.Status, schema.Version,
            schema.InputSchemaJson, model.Key, model.RequiresQuote,
            db.Set<ServicePriceVersion>()
                .Where(v => v.ServiceId == service.Id && v.Version == service.CurrentPriceVersion)
                .Select(v => v.RulesJson).FirstOrDefault());

    public async Task<IReadOnlyList<ServiceRecord>> ListByProviderAsync(Guid providerId, bool publishedOnly, CancellationToken cancellationToken)
    {
        var records = await Records(db.Set<Service>().AsNoTracking()
                .Where(s => s.ProviderId == providerId && (!publishedOnly || s.Status == ServiceStatus.Published)))
            .ToListAsync(cancellationToken);
        // A provider's menu is small; ordering in memory keeps the joined projection translatable.
        return [.. records.OrderBy(r => r.CategoryName).ThenBy(r => r.Service.Name).ThenBy(r => r.Service.Id)];
    }

    public Task<ServiceRecord?> FindAsync(Guid serviceId, bool tracked, CancellationToken cancellationToken)
    {
        var services = db.Set<Service>().Where(s => s.Id == serviceId);
        return Records(tracked ? services : services.AsNoTracking()).FirstOrDefaultAsync(cancellationToken);
    }

    public Task<int> CountPublishedAsync(Guid providerId, CancellationToken cancellationToken) =>
        db.Set<Service>().CountAsync(s => s.ProviderId == providerId && s.Status == ServiceStatus.Published, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<Guid>>> PublishedProvidersByCategoryAsync(CancellationToken cancellationToken)
    {
        var pairs = await db.Set<Service>().AsNoTracking().Where(s => s.Status == ServiceStatus.Published)
            .Select(s => new { s.CategoryId, s.ProviderId }).Distinct().ToListAsync(cancellationToken);
        return pairs.GroupBy(p => p.CategoryId)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<Guid>)[.. g.Select(p => p.ProviderId)]);
    }

    public void Add(Service service) => db.Set<Service>().Add(service);

    public void Add(ServicePriceVersion version) => db.Set<ServicePriceVersion>().Add(version);

    public void SetOriginalRowVersion(Service service, byte[] rowVersion) =>
        db.Set<Service>().Entry(service).Property(s => s.RowVersion).OriginalValue = rowVersion;

    public Task SaveAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
