using System.Text.Json;
using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.Modules.Catalog.DataAccess;
using Marketplace.Modules.Catalog.DataObjects;
using Marketplace.Modules.Pricing.BusinessObjects;
using Marketplace.Modules.Pricing.Managers;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Modules.Catalog.Managers;

public interface IServiceManager
{
    Task<IReadOnlyList<ServiceSummary>> ListForProviderAsync(Guid providerId, CancellationToken cancellationToken);
    Task<ServiceDetails> CreateAsync(Guid providerId, ServiceDraft draft, CancellationToken cancellationToken);
    Task<ServiceDetails> GetAsync(Guid serviceId, CancellationToken cancellationToken);
    Task<ServiceDetails> UpdateAsync(Guid serviceId, ServiceDraft draft, string? rowVersion, CancellationToken cancellationToken);
    Task<ServiceDetails> SetStatusAsync(Guid serviceId, ServiceStatus status, CancellationToken cancellationToken);
    /// <summary>Prices a scope with the service's current rules, published or not.</summary>
    Task<PriceBreakdown> PreviewPriceAsync(Guid serviceId, IReadOnlyDictionary<string, JsonElement>? inputs,
        IReadOnlyCollection<string>? addOns, CancellationToken cancellationToken);
    /// <summary>The storefront menu of an active provider.</summary>
    Task<IReadOnlyList<PublicService>> ListPublicAsync(string providerSlug, CancellationToken cancellationToken);
    /// <summary>One published service of an active provider, with who offers it.</summary>
    Task<(PublicService Service, ProviderRef Provider)> GetPublicAsync(Guid serviceId, CancellationToken cancellationToken);
}

internal sealed class ServiceManager(
    IServiceStore services, ICatalogStore catalog, IPricingManager pricing, IProviderDirectory providers,
    ICurrentActor actor, IAuditLog audit, TimeProvider clock) : IServiceManager
{
    public async Task<IReadOnlyList<ServiceSummary>> ListForProviderAsync(Guid providerId, CancellationToken cancellationToken)
    {
        RequireMember(providerId, ProviderRole.Staff, forWrite: false);
        return [.. (await services.ListByProviderAsync(providerId, publishedOnly: false, cancellationToken)).Select(ToSummary)];
    }

    public async Task<ServiceDetails> CreateAsync(Guid providerId, ServiceDraft draft, CancellationToken cancellationToken)
    {
        RequireMember(providerId, ProviderRole.Owner, forWrite: true);
        if (await providers.FindAsync(providerId, cancellationToken) is null) throw Errors.NotFound("Provider not found.");

        var category = draft.CategoryId is { } categoryId ? await catalog.FindCategoryDetailsAsync(categoryId, cancellationToken) : null;
        if (category is null) throw Errors.Invalid("categoryId", "Choose a category.");
        if (category.Category.Status != CategoryStatus.Active || category.CurrentSchema is null)
            throw Errors.Invalid("categoryId", "This category is not open for services yet.");

        var schema = category.CurrentSchema;
        var requiresQuote = await catalog.PricingModelRequiresQuoteAsync(schema.PricingModelKey, cancellationToken);
        Validate(draft, schema.InputSchema, requiresQuote);

        var now = clock.GetUtcNow();
        var service = new Service
        {
            Id = Guid.CreateVersion7(), ProviderId = providerId, CategoryId = category.Category.Id, SchemaId = schema.Id,
            Name = draft.Name!.Trim(), Description = draft.Description?.Trim() ?? "", DurationMinutes = draft.DurationMinutes,
            Status = ServiceStatus.Draft, CreatedAtUtc = now, UpdatedAtUtc = now,
        };
        services.Add(service);
        if (!requiresQuote) AddPriceVersion(service, draft.PriceRules!, now);
        audit.Record("service.created", "Service", service.Id.ToString(), data: new { providerId, category = category.Category.Slug });
        await services.SaveAsync(cancellationToken);
        return await GetAsync(service.Id, cancellationToken);
    }

    public async Task<ServiceDetails> GetAsync(Guid serviceId, CancellationToken cancellationToken)
    {
        var record = await FindAsync(serviceId, tracked: false, cancellationToken);
        RequireMember(record.Service.ProviderId, ProviderRole.Staff, forWrite: false);
        return ToDetails(record);
    }

    public async Task<ServiceDetails> UpdateAsync(Guid serviceId, ServiceDraft draft, string? rowVersion, CancellationToken cancellationToken)
    {
        var record = await FindAsync(serviceId, tracked: true, cancellationToken);
        var service = record.Service;
        RequireMember(service.ProviderId, ProviderRole.Owner, forWrite: true);
        if (draft.CategoryId is { } categoryId && categoryId != service.CategoryId)
            throw Errors.Invalid("categoryId", "A service cannot move to another category. Create a new service instead.");
        Validate(draft, InputSchemaDefinition.FromJson(record.InputSchemaJson), record.RequiresQuote);

        services.SetOriginalRowVersion(service, ParseRowVersion(rowVersion));
        var now = clock.GetUtcNow();
        service.Name = draft.Name!.Trim();
        service.Description = draft.Description?.Trim() ?? "";
        service.DurationMinutes = draft.DurationMinutes;
        service.UpdatedAtUtc = now;

        // Prices are never edited in place: a change adds a version, so existing quotes and
        // bookings keep the rules they were made with.
        var priceChanged = !record.RequiresQuote && draft.PriceRules!.ToJson() != record.RulesJson;
        if (priceChanged) AddPriceVersion(service, draft.PriceRules!, now);
        audit.Record("service.updated", "Service", service.Id.ToString(), data: new { priceChanged, priceVersion = service.CurrentPriceVersion });
        await SaveAsync(cancellationToken);
        return await GetAsync(serviceId, cancellationToken);
    }

    public async Task<ServiceDetails> SetStatusAsync(Guid serviceId, ServiceStatus status, CancellationToken cancellationToken)
    {
        var record = await FindAsync(serviceId, tracked: true, cancellationToken);
        var service = record.Service;
        RequireMember(service.ProviderId, ProviderRole.Owner, forWrite: true);
        if (status == ServiceStatus.Published && record.CategoryStatus != CategoryStatus.Active)
            throw Errors.Conflict("This category is not open for services.");

        if (service.Status != status)
        {
            service.Status = status;
            service.UpdatedAtUtc = clock.GetUtcNow();
            audit.Record($"service.{status.ToString().ToLowerInvariant()}", "Service", service.Id.ToString());
            await SaveAsync(cancellationToken);
        }
        return await GetAsync(serviceId, cancellationToken);
    }

    public async Task<PriceBreakdown> PreviewPriceAsync(Guid serviceId, IReadOnlyDictionary<string, JsonElement>? inputs,
        IReadOnlyCollection<string>? addOns, CancellationToken cancellationToken)
    {
        var record = await FindAsync(serviceId, tracked: false, cancellationToken);
        RequireMember(record.Service.ProviderId, ProviderRole.Staff, forWrite: false);
        if (record.RequiresQuote || record.RulesJson is null)
            throw Errors.Conflict("This service is priced by quote, so there is no price to preview.");

        var schema = InputSchemaDefinition.FromJson(record.InputSchemaJson);
        var rules = PriceRules.FromJson(record.RulesJson);
        var errors = new ValidationErrors();
        var scope = ScopeRules.Normalize(schema, inputs, errors);
        var known = (rules.AddOns ?? []).Select(a => a.Key).ToHashSet();
        foreach (var addOn in (addOns ?? []).Where(a => !known.Contains(a))) errors.Add("addOns", $"Unknown add-on '{addOn}'.");
        errors.ThrowIfAny();

        var labels = (schema.Fields ?? []).ToDictionary(f => f.Key!, f => f.Label!);
        return pricing.Calculate(rules, scope, addOns ?? [], key => labels.GetValueOrDefault(key, key));
    }

    public async Task<IReadOnlyList<PublicService>> ListPublicAsync(string providerSlug, CancellationToken cancellationToken)
    {
        var provider = await providers.FindBySlugAsync(providerSlug, cancellationToken);
        if (provider is not { IsActive: true }) throw Errors.NotFound("Provider not found.");

        var records = await services.ListByProviderAsync(provider.Id, publishedOnly: true, cancellationToken);
        return [.. records.Where(r => r.CategoryStatus == CategoryStatus.Active).Select(ToPublic)];
    }

    public async Task<(PublicService Service, ProviderRef Provider)> GetPublicAsync(Guid serviceId, CancellationToken cancellationToken)
    {
        var record = (await services.ListPublishedAsync([serviceId], cancellationToken)).FirstOrDefault();
        if (record is null || record.CategoryStatus != CategoryStatus.Active) throw Errors.NotFound("Service not found.");
        var provider = await providers.FindAsync(record.Service.ProviderId, cancellationToken);
        if (provider is not { IsActive: true }) throw Errors.NotFound("Service not found.");
        return (ToPublic(record), provider);
    }

    private PublicService ToPublic(ServiceRecord r)
    {
        var schema = InputSchemaDefinition.FromJson(r.InputSchemaJson);
        var rules = r.RulesJson is null ? null : PriceRules.FromJson(r.RulesJson);
        return new PublicService(r.Service.Id, r.CategorySlug, r.CategoryName, r.Service.Name, r.Service.Description,
            r.Service.DurationMinutes, r.PricingModelKey, r.RequiresQuote, StartingAmount(r, schema, rules), pricing.Currency, schema,
            [.. (rules?.AddOns ?? []).Select(a => new PublicAddOn(a.Key!, a.Label!, a.Amount))]);
    }

    // ---- helpers ---------------------------------------------------------------------------

    private void Validate(ServiceDraft draft, InputSchemaDefinition schema, bool requiresQuote)
    {
        var errors = new ValidationErrors()
            .Required("name", draft.Name, ServiceRules.MaxNameLength)
            .Optional("description", draft.Description, ServiceRules.MaxDescriptionLength);
        if (draft.DurationMinutes is < ServiceRules.MinDurationMinutes or > ServiceRules.MaxDurationMinutes)
            errors.Add("durationMinutes", $"Must be between {ServiceRules.MinDurationMinutes} minutes and 24 hours.");
        if (requiresQuote)
        {
            if (draft.PriceRules is not null) errors.Add("priceRules", "This category is priced by quote; leave price rules empty.");
        }
        else pricing.ValidateRules(draft.PriceRules, ScopeRules.ToPricingFields(schema), errors);
        errors.ThrowIfAny();
    }

    private void AddPriceVersion(Service service, PriceRules rules, DateTimeOffset now)
    {
        service.CurrentPriceVersion += 1;
        services.Add(new ServicePriceVersion
        {
            Id = Guid.CreateVersion7(), ServiceId = service.Id, ProviderId = service.ProviderId,
            Version = service.CurrentPriceVersion, RulesJson = rules.ToJson(), Currency = rules.Currency!,
            EffectiveAtUtc = now, CreatedByUserId = actor.UserId,
        });
    }

    private async Task<ServiceRecord> FindAsync(Guid serviceId, bool tracked, CancellationToken cancellationToken) =>
        await services.FindAsync(serviceId, tracked, cancellationToken) ?? throw Errors.NotFound("Service not found.");

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await services.SaveAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw Errors.Stale();
        }
    }

    private void RequireMember(Guid providerId, ProviderRole minimum, bool forWrite)
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        var platformAccess = forWrite ? actor.CanWriteAllTenants : actor.CanReadAllTenants;
        if (!actor.HasProviderRole(providerId, minimum) && !platformAccess) throw Errors.Forbidden();
    }

    private static byte[] ParseRowVersion(string? rowVersion)
    {
        var buffer = new byte[8];
        if (!string.IsNullOrEmpty(rowVersion) && Convert.TryFromBase64String(rowVersion, buffer, out var written) && written == 8) return buffer;
        throw Errors.Invalid("rowVersion", "Send the rowVersion you last read.");
    }

    private long? StartingAmount(ServiceRecord record, InputSchemaDefinition schema, PriceRules? rules) =>
        rules is null || record.RequiresQuote ? null : pricing.StartingAmount(rules, ScopeRules.ToPricingFields(schema));

    private ServiceSummary ToSummary(ServiceRecord r)
    {
        var rules = r.RulesJson is null ? null : PriceRules.FromJson(r.RulesJson);
        return new ServiceSummary(r.Service.Id, r.Service.ProviderId, r.Service.CategoryId, r.CategoryName, r.Service.Name,
            r.Service.Status, r.PricingModelKey, r.RequiresQuote, r.Service.DurationMinutes,
            StartingAmount(r, InputSchemaDefinition.FromJson(r.InputSchemaJson), rules), pricing.Currency);
    }

    private ServiceDetails ToDetails(ServiceRecord r) =>
        new(ToSummary(r), r.Service.Description, r.SchemaVersion, InputSchemaDefinition.FromJson(r.InputSchemaJson),
            r.RulesJson is null ? null : PriceRules.FromJson(r.RulesJson), r.Service.CurrentPriceVersion,
            Convert.ToBase64String(r.Service.RowVersion));
}

/// <summary>What other modules may ask about service menus. Read-only and free of other module dependencies.</summary>
internal sealed class ServiceCatalog(IServiceStore services, ICatalogStore catalog) : IServiceCatalog
{
    public Task<int> CountPublishedServicesAsync(Guid providerId, CancellationToken cancellationToken) =>
        services.CountPublishedAsync(providerId, cancellationToken);

    public async Task<CategoryRef?> FindOpenCategoryAsync(Guid categoryId, CancellationToken cancellationToken) =>
        await catalog.FindCategoryAsync(categoryId, cancellationToken) is { Status: CategoryStatus.Active } category
            ? new CategoryRef(category.Id, category.Slug, category.Name)
            : null;

    public async Task<IReadOnlyList<PublishedServiceRef>> ListPublishedInCategoryAsync(Guid categoryId, IReadOnlyCollection<Guid> providerIds, CancellationToken cancellationToken) =>
        [.. (await services.ListPublishedInCategoryAsync(categoryId, providerIds, cancellationToken))
            .Where(r => r.CategoryStatus == CategoryStatus.Active)
            .Select(r => new PublishedServiceRef(r.Service.Id, r.Service.ProviderId, r.Service.CategoryId, r.Service.Name, r.Service.DurationMinutes))];
}
