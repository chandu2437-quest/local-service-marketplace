using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.Modules.Catalog.DataAccess;
using Marketplace.Modules.Catalog.DataObjects;
using Marketplace.SharedKernel;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.ModuleContracts;

namespace Marketplace.Modules.Catalog.Managers;

public interface ICatalogManager
{
    Task<IReadOnlyList<PricingModelInfo>> ListPricingModelsAsync(CancellationToken cancellationToken);
    /// <summary>Active and coming-soon categories; platform staff also see hidden ones.</summary>
    Task<IReadOnlyList<CategorySummary>> ListCategoriesAsync(CancellationToken cancellationToken);
    Task<CategoryDetails> GetCategoryAsync(string slug, CancellationToken cancellationToken);
    Task<CategorySummary> CreateCategoryAsync(NewCategory input, CancellationToken cancellationToken);
    /// <summary>Publishes the next immutable schema version of a category.</summary>
    Task<ServiceSchemaInfo> PublishSchemaAsync(Guid categoryId, NewServiceSchema input, CancellationToken cancellationToken);
}

internal sealed class CatalogManager(
    ICatalogStore store, IServiceStore services, IProviderDirectory providers, ICurrentActor actor, IAuditLog audit, TimeProvider clock)
    : ICatalogManager
{
    private bool IsStaff => actor.PlatformRole is PlatformRole.Admin or PlatformRole.Support;

    public Task<IReadOnlyList<PricingModelInfo>> ListPricingModelsAsync(CancellationToken cancellationToken) =>
        store.ListPricingModelsAsync(cancellationToken);

    public async Task<IReadOnlyList<CategorySummary>> ListCategoriesAsync(CancellationToken cancellationToken)
    {
        var categories = await store.ListCategoriesAsync(includeHidden: IsStaff, cancellationToken);

        // Inventory per category: providers that are publicly visible and have a published service.
        var byCategory = await services.PublishedProvidersByCategoryAsync(cancellationToken);
        var active = await providers.FilterActiveAsync([.. byCategory.Values.SelectMany(ids => ids).Distinct()], cancellationToken);
        return [.. categories.Select(c => c with
        {
            ActiveProviderCount = byCategory.GetValueOrDefault(c.Id)?.Count(active.Contains) ?? 0,
        })];
    }

    public async Task<CategoryDetails> GetCategoryAsync(string slug, CancellationToken cancellationToken) =>
        await store.FindCategoryAsync(slug, includeHidden: IsStaff, cancellationToken) ?? throw Errors.NotFound("Category not found.");

    public async Task<CategorySummary> CreateCategoryAsync(NewCategory input, CancellationToken cancellationToken)
    {
        RequireAdmin();
        var errors = new ValidationErrors()
            .Required("name", input.Name, 100)
            .Optional("description", input.Description, 500);
        var slug = string.IsNullOrWhiteSpace(input.Slug) ? Slug.From(input.Name) : input.Slug.Trim();
        if (!errors.Any && !Slug.IsValid(slug)) errors.Add("slug", "Use lower-case letters, digits and hyphens.");
        if (!Enum.IsDefined(input.Status)) errors.Add("status", "Unknown status.");
        if (input.Synonyms is { } synonyms && (synonyms.Count > 30 || synonyms.Any(s => string.IsNullOrWhiteSpace(s) || s.Length > 50)))
            errors.Add("synonyms", "At most 30 synonyms of up to 50 characters.");
        if (input.ParentId is { } parentId && await store.FindCategoryAsync(parentId, cancellationToken) is null)
            errors.Add("parentId", "Parent category not found.");
        errors.ThrowIfAny();
        if (await store.CategorySlugExistsAsync(slug, cancellationToken))
            throw Errors.Conflict($"A category with slug '{slug}' already exists.");

        var category = new Category
        {
            Id = Guid.CreateVersion7(),
            ParentId = input.ParentId,
            Slug = slug,
            Name = input.Name!.Trim(),
            Description = input.Description?.Trim() ?? "",
            Status = input.Status,
            SortOrder = input.SortOrder,
            Synonyms = [.. (input.Synonyms ?? []).Select(s => s.Trim().ToLowerInvariant()).Distinct()],
            CreatedAtUtc = clock.GetUtcNow(),
        };
        store.Add(category);
        audit.Record("category.created", "Category", category.Id.ToString(), data: new { category.Slug });
        await store.SaveAsync(cancellationToken);
        return CatalogStore.ToSummary(category, null, null);
    }

    public async Task<ServiceSchemaInfo> PublishSchemaAsync(Guid categoryId, NewServiceSchema input, CancellationToken cancellationToken)
    {
        RequireAdmin();
        var errors = new ValidationErrors();
        if (string.IsNullOrWhiteSpace(input.PricingModelKey) || !await store.PricingModelExistsAsync(input.PricingModelKey, cancellationToken))
            errors.Add("pricingModelKey", "Unknown pricing model.");
        InputSchemaRules.Validate(input.InputSchema, errors);
        errors.ThrowIfAny();

        var category = await store.FindCategoryAsync(categoryId, cancellationToken) ?? throw Errors.NotFound("Category not found.");
        var schema = new ServiceSchema
        {
            Id = Guid.CreateVersion7(),
            CategoryId = category.Id,
            // The unique (category, version) index rejects a concurrent publish of the same version.
            Version = await store.LatestSchemaVersionAsync(category.Id, cancellationToken) + 1,
            PricingModelKey = input.PricingModelKey!,
            InputSchemaJson = input.InputSchema!.ToJson(),
            PublishedAtUtc = clock.GetUtcNow(),
            PublishedByUserId = actor.UserId,
        };
        store.Add(schema);
        audit.Record("category.schema_published", "Category", category.Id.ToString(),
            data: new { schema.Version, schema.PricingModelKey });
        await store.SaveAsync(cancellationToken);
        return new ServiceSchemaInfo(schema.Id, schema.Version, schema.PricingModelKey, input.InputSchema, schema.PublishedAtUtc);
    }

    private void RequireAdmin()
    {
        if (actor.PlatformRole != PlatformRole.Admin) throw Errors.Forbidden();
    }
}
