using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.Modules.Catalog.DataObjects;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Modules.Catalog.DataAccess;

public interface ICatalogStore
{
    Task<IReadOnlyList<PricingModelInfo>> ListPricingModelsAsync(CancellationToken cancellationToken);
    Task<bool> PricingModelExistsAsync(string key, CancellationToken cancellationToken);
    Task<IReadOnlyList<CategorySummary>> ListCategoriesAsync(bool includeHidden, CancellationToken cancellationToken);
    Task<CategoryDetails?> FindCategoryAsync(string slug, bool includeHidden, CancellationToken cancellationToken);
    Task<Category?> FindCategoryAsync(Guid id, CancellationToken cancellationToken);
    Task<CategoryDetails?> FindCategoryDetailsAsync(Guid id, CancellationToken cancellationToken);
    Task<bool> PricingModelRequiresQuoteAsync(string key, CancellationToken cancellationToken);
    Task<bool> CategorySlugExistsAsync(string slug, CancellationToken cancellationToken);
    Task<int> LatestSchemaVersionAsync(Guid categoryId, CancellationToken cancellationToken);
    void Add(Category category);
    void Add(ServiceSchema schema);
    Task SaveAsync(CancellationToken cancellationToken);
}

internal sealed class CatalogStore(IMarketplaceDb db) : ICatalogStore
{
    public async Task<IReadOnlyList<PricingModelInfo>> ListPricingModelsAsync(CancellationToken cancellationToken) =>
        await db.Set<PricingModel>().AsNoTracking().OrderBy(m => m.SortOrder)
            .Select(m => new PricingModelInfo(m.Key, m.Name, m.Description, m.RequiresQuote)).ToListAsync(cancellationToken);

    public Task<bool> PricingModelExistsAsync(string key, CancellationToken cancellationToken) =>
        db.Set<PricingModel>().AnyAsync(m => m.Key == key, cancellationToken);

    public async Task<IReadOnlyList<CategorySummary>> ListCategoriesAsync(bool includeHidden, CancellationToken cancellationToken)
    {
        var categories = await db.Set<Category>().AsNoTracking()
            .Where(c => includeHidden || c.Status != CategoryStatus.Hidden)
            .OrderBy(c => c.SortOrder).ThenBy(c => c.Name).ToListAsync(cancellationToken);

        // Latest schema version per category.
        var ids = categories.Select(c => c.Id).ToList();
        var schemas = await db.Set<ServiceSchema>().AsNoTracking()
            .Where(s => ids.Contains(s.CategoryId))
            .Select(s => new { s.CategoryId, s.Version, s.PricingModelKey }).ToListAsync(cancellationToken);
        var latest = schemas.GroupBy(s => s.CategoryId).ToDictionary(g => g.Key, g => g.MaxBy(s => s.Version)!);

        return [.. categories.Select(c => ToSummary(c, latest.GetValueOrDefault(c.Id)?.Version, latest.GetValueOrDefault(c.Id)?.PricingModelKey))];
    }

    public async Task<CategoryDetails?> FindCategoryAsync(string slug, bool includeHidden, CancellationToken cancellationToken) =>
        await WithCurrentSchemaAsync(await db.Set<Category>().AsNoTracking()
            .FirstOrDefaultAsync(c => c.Slug == slug && (includeHidden || c.Status != CategoryStatus.Hidden), cancellationToken), cancellationToken);

    public async Task<CategoryDetails?> FindCategoryDetailsAsync(Guid id, CancellationToken cancellationToken) =>
        await WithCurrentSchemaAsync(await db.Set<Category>().AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, cancellationToken), cancellationToken);

    public Task<bool> PricingModelRequiresQuoteAsync(string key, CancellationToken cancellationToken) =>
        db.Set<PricingModel>().Where(m => m.Key == key).Select(m => m.RequiresQuote).FirstOrDefaultAsync(cancellationToken);

    private async Task<CategoryDetails?> WithCurrentSchemaAsync(Category? category, CancellationToken cancellationToken)
    {
        if (category is null) return null;

        var schema = await db.Set<ServiceSchema>().AsNoTracking()
            .Where(s => s.CategoryId == category.Id).OrderByDescending(s => s.Version).FirstOrDefaultAsync(cancellationToken);
        return new CategoryDetails(
            ToSummary(category, schema?.Version, schema?.PricingModelKey),
            schema is null
                ? null
                : new ServiceSchemaInfo(schema.Id, schema.Version, schema.PricingModelKey,
                    InputSchemaDefinition.FromJson(schema.InputSchemaJson), schema.PublishedAtUtc));
    }

    public Task<Category?> FindCategoryAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Category>().FirstOrDefaultAsync(c => c.Id == id, cancellationToken);

    public Task<bool> CategorySlugExistsAsync(string slug, CancellationToken cancellationToken) =>
        db.Set<Category>().AnyAsync(c => c.Slug == slug, cancellationToken);

    public async Task<int> LatestSchemaVersionAsync(Guid categoryId, CancellationToken cancellationToken) =>
        await db.Set<ServiceSchema>().Where(s => s.CategoryId == categoryId).MaxAsync(s => (int?)s.Version, cancellationToken) ?? 0;

    public void Add(Category category) => db.Set<Category>().Add(category);

    public void Add(ServiceSchema schema) => db.Set<ServiceSchema>().Add(schema);

    public Task SaveAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    internal static CategorySummary ToSummary(Category c, int? schemaVersion, string? pricingModelKey) =>
        new(c.Id, c.ParentId, c.Slug, c.Name, c.Description, c.Status, c.Synonyms, schemaVersion, pricingModelKey);
}
