using System.Text.Json;
using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.Modules.Catalog.DataAccess;
using Marketplace.Modules.Pricing.BusinessObjects;
using Marketplace.Modules.Pricing.Managers;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.ModuleContracts;

namespace Marketplace.Modules.Catalog.Managers;

/// <summary>
/// Prices published services for a consumer's scope. Search, comparison and quotes all come
/// through here, so the same scope always produces the same totals. Callers decide which
/// providers are eligible (active, serving the location); this manager never exposes drafts.
/// </summary>
public interface IServiceOfferManager
{
    /// <summary>Every published service of the category offered by the given providers, priced for one scope.</summary>
    Task<ScopedOffers> PriceCategoryAsync(string categorySlug, IReadOnlyDictionary<string, JsonElement>? inputs,
        IReadOnlyCollection<Guid> providerIds, CancellationToken cancellationToken);

    /// <summary>The given services, which must share a category, priced for one scope.</summary>
    Task<ScopedOffers> PriceServicesAsync(IReadOnlyCollection<Guid> serviceIds, IReadOnlyDictionary<string, JsonElement>? inputs,
        CancellationToken cancellationToken);

    /// <summary>One service priced for a scope and chosen add-ons, against the questions it was written for.</summary>
    Task<ScopedOffers> PriceServiceAsync(Guid serviceId, IReadOnlyDictionary<string, JsonElement>? inputs,
        IReadOnlyCollection<string>? addOns, CancellationToken cancellationToken);

    /// <summary>
    /// Freezes a price a provider offered for a customer's request and the customer accepted,
    /// as a quote for the signed-in customer. The price is the provider's own, so it works for
    /// quote-only services too; it is valid for as long as the offer is.
    /// </summary>
    Task<QuoteSnapshot> QuoteAgreedPriceAsync(AgreedPrice agreed, CancellationToken cancellationToken);
}

/// <summary>An accepted offer, as needed to freeze its price. The place is approximate (postal code level).</summary>
public sealed record AgreedPrice(
    Guid OfferId, Guid ServiceId, long Amount, int DurationMinutes, string Request, string? Included, string? Exclusions,
    string PostalCode, string City, string Region, DateTimeOffset ValidUntilUtc);

internal sealed class ServiceOfferManager(
    IServiceStore services, ICatalogStore catalog, IPricingManager pricing, IQuoteManager quotes, IProviderDirectory providers, IDealManager deals) : IServiceOfferManager
{
    public async Task<QuoteSnapshot> QuoteAgreedPriceAsync(AgreedPrice agreed, CancellationToken cancellationToken)
    {
        var record = (await services.ListPublishedAsync([agreed.ServiceId], cancellationToken)).FirstOrDefault();
        var provider = record is null ? null : await providers.FindAsync(record.Service.ProviderId, cancellationToken);
        if (record is null || record.CategoryStatus != CategoryStatus.Active || provider is not { IsActive: true })
            throw Errors.Conflict("This provider no longer offers that service, so the offer cannot be accepted.");

        var errors = new ValidationErrors();
        var price = pricing.Stated(agreed.Amount, "Agreed price", "amount", errors);
        errors.ThrowIfAny();

        var scope = new List<QuoteScopeLine> { new("request", "What you asked for", agreed.Request, agreed.Request) };
        if (!string.IsNullOrWhiteSpace(agreed.Included)) scope.Add(new("included", "Included", agreed.Included, agreed.Included));
        if (!string.IsNullOrWhiteSpace(agreed.Exclusions)) scope.Add(new("exclusions", "Not included", agreed.Exclusions, agreed.Exclusions));
        return await quotes.CreateAsync(new NewQuote(
            record.Service.Id, provider.Id, record.Service.CategoryId, PriceVersionId: null, record.Service.CurrentPriceVersion,
            record.Service.Name, provider.DisplayName, record.CategoryName, agreed.DurationMinutes,
            scope, new Dictionary<string, object>(), [], price, agreed.PostalCode, agreed.City, agreed.Region)
        {
            SourceOfferId = agreed.OfferId, ExpiresAtUtc = agreed.ValidUntilUtc,
        }, cancellationToken);
    }

    public async Task<ScopedOffers> PriceCategoryAsync(string categorySlug, IReadOnlyDictionary<string, JsonElement>? inputs,
        IReadOnlyCollection<Guid> providerIds, CancellationToken cancellationToken)
    {
        var category = await OpenCategoryAsync(categorySlug, cancellationToken);
        var records = await services.ListPublishedInCategoryAsync(category.Category.Id, providerIds, cancellationToken);
        return await PriceAsync(category, inputs, records, cancellationToken);
    }

    public async Task<ScopedOffers> PriceServicesAsync(IReadOnlyCollection<Guid> serviceIds, IReadOnlyDictionary<string, JsonElement>? inputs,
        CancellationToken cancellationToken)
    {
        var records = (await services.ListPublishedAsync(serviceIds, cancellationToken))
            .Where(r => r.CategoryStatus == CategoryStatus.Active).ToList();
        if (records.Count != serviceIds.Distinct().Count()) throw Errors.NotFound("One of these services is no longer available.");
        if (records.Select(r => r.Service.CategoryId).Distinct().Count() > 1)
            throw Errors.Invalid("serviceIds", "Only services of the same kind can be compared.");
        var category = await OpenCategoryAsync(records[0].CategorySlug, cancellationToken);
        // Keep the order the caller asked for.
        var order = serviceIds.Distinct().ToList();
        return await PriceAsync(category, inputs, [.. records.OrderBy(r => order.IndexOf(r.Service.Id))], cancellationToken);
    }

    public async Task<ScopedOffers> PriceServiceAsync(Guid serviceId, IReadOnlyDictionary<string, JsonElement>? inputs,
        IReadOnlyCollection<string>? addOns, CancellationToken cancellationToken)
    {
        var record = (await services.ListPublishedAsync([serviceId], cancellationToken)).FirstOrDefault();
        if (record is null || record.CategoryStatus != CategoryStatus.Active) throw Errors.NotFound("Service not found.");

        var schema = InputSchemaDefinition.FromJson(record.InputSchemaJson);
        var rules = record.RulesJson is null ? null : PriceRules.FromJson(record.RulesJson);
        var errors = new ValidationErrors();
        var values = ScopeRules.Normalize(schema, inputs, errors);
        var selected = (addOns ?? []).Distinct().ToList();
        var known = (rules?.AddOns ?? []).Select(a => a.Key).ToHashSet();
        foreach (var addOn in selected.Where(a => !known.Contains(a))) errors.Add("addOns", $"Unknown add-on '{addOn}'.");
        errors.ThrowIfAny();

        var scope = new OfferScope(record.Service.CategoryId, record.CategorySlug, record.CategoryName, record.SchemaVersion,
            OfferRules.Describe(schema, values)) { Values = OfferRules.ToValues(values) };
        var discount = (await deals.DiscountsAsync([record.Service.Id], cancellationToken)).GetValueOrDefault(record.Service.Id);
        return new ScopedOffers(scope, [ToOffer(record, schema, rules, values, selected, scopeMatches: true, discount)]);
    }

    // ---- helpers ---------------------------------------------------------------------------

    private async Task<CategoryDetails> OpenCategoryAsync(string slug, CancellationToken cancellationToken)
    {
        var category = await catalog.FindCategoryAsync(slug, includeHidden: false, cancellationToken);
        if (category is null) throw Errors.NotFound("Category not found.");
        if (category.Category.Status != CategoryStatus.Active || category.CurrentSchema is null)
            throw Errors.Conflict("This category is not open yet.");
        return category;
    }

    private async Task<ScopedOffers> PriceAsync(CategoryDetails category, IReadOnlyDictionary<string, JsonElement>? inputs, IReadOnlyList<ServiceRecord> records,
        CancellationToken cancellationToken)
    {
        var current = category.CurrentSchema!;
        var errors = new ValidationErrors();
        var values = ScopeRules.Normalize(current.InputSchema, inputs, errors);
        errors.ThrowIfAny();

        var scope = new OfferScope(category.Category.Id, category.Category.Slug, category.Category.Name, current.Version,
            OfferRules.Describe(current.InputSchema, values)) { Values = OfferRules.ToValues(values) };
        // Deals in force are part of the price: the same scope gives the same total wherever it is shown.
        var discounts = await deals.DiscountsAsync([.. records.Select(r => r.Service.Id)], cancellationToken);
        return new ScopedOffers(scope, [.. records.Where(r => r.CategoryStatus == CategoryStatus.Active).Select(record =>
            ToOffer(record, current.InputSchema, record.RulesJson is null ? null : PriceRules.FromJson(record.RulesJson), values, [],
                // Only services written for the current questions answer exactly this scope.
                scopeMatches: record.SchemaVersion == current.Version, discounts.GetValueOrDefault(record.Service.Id)))]);
    }

    private ServiceOffer ToOffer(ServiceRecord record, InputSchemaDefinition schema, PriceRules? rules,
        IReadOnlyDictionary<string, ScopeValue> values, IReadOnlyList<string> selectedAddOns, bool scopeMatches, PriceDiscount? discount)
    {
        var mode = record.RequiresQuote || rules is null ? OfferPricing.QuoteRequired
            : scopeMatches ? OfferPricing.Priced : OfferPricing.ScopeDiffers;
        var labels = (schema.Fields ?? []).ToDictionary(f => f.Key!, f => f.Label!);
        var price = mode == OfferPricing.Priced
            ? pricing.Calculate(rules!, values, selectedAddOns, key => labels.GetValueOrDefault(key, key), discount)
            : null;
        return new ServiceOffer(record.Service.Id, record.Service.ProviderId, record.Service.Name, record.Service.Description,
            record.Service.DurationMinutes, mode, price, mode == OfferPricing.Priced ? record.PriceVersionId : null,
            record.Service.CurrentPriceVersion, [.. (rules?.AddOns ?? []).Select(a => new PublicAddOn(a.Key!, a.Label!, a.Amount))], selectedAddOns);
    }
}
