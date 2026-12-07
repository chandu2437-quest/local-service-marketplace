using Marketplace.Modules.Catalog.BusinessObjects;
using Marketplace.Modules.Catalog.DataAccess;
using Marketplace.Modules.Catalog.DataObjects;
using Marketplace.Modules.Pricing.BusinessObjects;
using Marketplace.Modules.Pricing.Managers;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Configuration;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Catalog.Managers;

/// <summary>
/// Deals (ADR 0013): a provider's time-limited percentage off one of its priced services.
/// A deal changes no price rule: while it is in force the pricing engine adds it as a line,
/// so every total a consumer sees, and every quote, shows the same discount.
/// Everything here is off while <c>FeatureFlags:LocalDeals</c> is off.
/// </summary>
public interface IDealManager
{
    Task<IReadOnlyList<DealView>> ListForProviderAsync(Guid providerId, CancellationToken cancellationToken);
    Task<DealView> CreateAsync(Guid providerId, NewDeal input, CancellationToken cancellationToken);
    /// <summary>Ends a deal now. Prices already frozen in quotes keep it.</summary>
    Task<DealView> EndAsync(Guid dealId, CancellationToken cancellationToken);
    /// <summary>Deals in force of the given providers, soonest to end first. The caller decides which providers are public.</summary>
    Task<IReadOnlyList<PublicDeal>> ListLiveAsync(IReadOnlyCollection<Guid> providerIds, CancellationToken cancellationToken);
    /// <summary>The discount in force for each of the given services; services without one are absent.</summary>
    Task<IReadOnlyDictionary<Guid, PriceDiscount>> DiscountsAsync(IReadOnlyCollection<Guid> serviceIds, CancellationToken cancellationToken);
}

internal sealed class DealManager(
    IDealStore store, IServiceStore services, IPricingManager pricing, ICurrentActor actor, IAuditLog audit,
    IOptions<FeatureFlagsOptions> flags, TimeProvider clock) : IDealManager
{
    private const int MaxListSize = 100;
    private bool Enabled => flags.Value.LocalDeals;

    public async Task<IReadOnlyList<DealView>> ListForProviderAsync(Guid providerId, CancellationToken cancellationToken)
    {
        Require(providerId, ProviderRole.Staff, forWrite: false);
        var deals = await store.ListByProviderAsync(providerId, MaxListSize, cancellationToken);
        var names = (await services.ListByProviderAsync(providerId, publishedOnly: false, cancellationToken)).ToDictionary(r => r.Service.Id, r => r.Service.Name);
        var now = clock.GetUtcNow();
        return [.. deals.Select(d => ToView(d, names.GetValueOrDefault(d.ServiceId, ""), now))];
    }

    public async Task<DealView> CreateAsync(Guid providerId, NewDeal input, CancellationToken cancellationToken)
    {
        Require(providerId, ProviderRole.Owner, forWrite: true);
        var now = clock.GetUtcNow();
        var errors = new ValidationErrors();
        DealRules.Validate(input, now, errors);
        errors.ThrowIfAny();

        var record = await services.FindAsync(input.ServiceId!.Value, tracked: false, cancellationToken);
        if (record is null || record.Service.ProviderId != providerId) throw Errors.Invalid("serviceId", "Choose one of your services.");
        if (record.Service.Status != ServiceStatus.Published) throw Errors.Invalid("serviceId", "Publish the service before putting a deal on it.");
        if (record.RequiresQuote || record.RulesJson is null)
            throw Errors.Invalid("serviceId", "A deal needs a service with a price. This one is priced by quote.");

        // Deals that ran out are closed first, so only a deal that still counts can stand in the way.
        foreach (var old in await store.ListOpenForServiceAsync(record.Service.Id, cancellationToken))
        {
            if (old.EndsAtUtc > now)
                throw Errors.Conflict("This service already has a deal. End it before starting another.", DealErrorCodes.ServiceHasDeal);
            old.EndedAtUtc = old.EndsAtUtc;
        }

        var deal = new Deal
        {
            Id = Guid.CreateVersion7(), ProviderId = providerId, ServiceId = record.Service.Id, Title = input.Title!.Trim(), PercentOff = input.PercentOff,
            StartsAtUtc = input.StartsAtUtc ?? now, EndsAtUtc = input.EndsAtUtc!.Value, CreatedAtUtc = now,
        };
        store.Add(deal);
        audit.Record("deal.created", "Deal", deal.Id.ToString(), data: new { deal.ServiceId, deal.PercentOff, deal.StartsAtUtc, deal.EndsAtUtc });
        if (!await store.TrySaveAsync(cancellationToken))
            throw Errors.Conflict("This service already has a deal. End it before starting another.", DealErrorCodes.ServiceHasDeal);
        return ToView(deal, record.Service.Name, now);
    }

    public async Task<DealView> EndAsync(Guid dealId, CancellationToken cancellationToken)
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        var deal = await store.FindAsync(dealId, cancellationToken) ?? throw Errors.NotFound("Deal not found.");
        Require(deal.ProviderId, ProviderRole.Owner, forWrite: true);
        var now = clock.GetUtcNow();
        if (deal.EndedAtUtc is null)
        {
            deal.EndedAtUtc = deal.EndsAtUtc <= now ? deal.EndsAtUtc : now;
            audit.Record("deal.ended", "Deal", deal.Id.ToString());
            await store.TrySaveAsync(cancellationToken);
        }
        var name = (await services.FindAsync(deal.ServiceId, tracked: false, cancellationToken))?.Service.Name ?? "";
        return ToView(deal, name, now);
    }

    public async Task<IReadOnlyList<PublicDeal>> ListLiveAsync(IReadOnlyCollection<Guid> providerIds, CancellationToken cancellationToken)
    {
        if (!Enabled) return [];
        var deals = await store.ListLiveForProvidersAsync(providerIds, clock.GetUtcNow(), MaxListSize, cancellationToken);
        var records = (await services.ListPublishedAsync([.. deals.Select(d => d.ServiceId)], cancellationToken))
            .Where(r => r.CategoryStatus == CategoryStatus.Active && r.RulesJson is not null).ToDictionary(r => r.Service.Id);
        return [.. deals.Where(d => records.ContainsKey(d.ServiceId)).Select(d =>
        {
            var record = records[d.ServiceId];
            var rules = PriceRules.FromJson(record.RulesJson!);
            var fields = ScopeRules.ToPricingFields(InputSchemaDefinition.FromJson(record.InputSchemaJson));
            // The lowest price with the deal: the same engine, the lowest scope, the same discount.
            var from = pricing.StartingAmount(rules, fields, new PriceDiscount(d.Title, d.PercentOff));
            return new PublicDeal(d.Id, d.ProviderId, d.ServiceId, record.Service.Name, record.CategorySlug, d.Title, d.PercentOff, d.EndsAtUtc, from, rules.Currency!);
        })];
    }

    public async Task<IReadOnlyDictionary<Guid, PriceDiscount>> DiscountsAsync(IReadOnlyCollection<Guid> serviceIds, CancellationToken cancellationToken)
    {
        if (!Enabled) return new Dictionary<Guid, PriceDiscount>();
        return (await store.ListLiveForServicesAsync(serviceIds, clock.GetUtcNow(), cancellationToken))
            .ToDictionary(d => d.ServiceId, d => new PriceDiscount(DealRules.LineLabel(d.Title, d.PercentOff), d.PercentOff));
    }

    private void Require(Guid providerId, ProviderRole minimum, bool forWrite)
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        if (!Enabled) throw Errors.NotFound();
        if (!actor.HasProviderRole(providerId, minimum) && !(forWrite ? actor.CanWriteAllTenants : actor.CanReadAllTenants)) throw Errors.Forbidden();
    }

    private static DealView ToView(Deal d, string serviceName, DateTimeOffset now) => new(
        d.Id, d.ProviderId, d.ServiceId, serviceName, d.Title, d.PercentOff, d.StartsAtUtc, d.EndsAtUtc,
        DealRules.StateOf(d.StartsAtUtc, d.EndsAtUtc, d.EndedAtUtc, now));
}
