using Marketplace.Modules.Payments.Managers;
using Marketplace.Modules.Pricing.Managers;
using Marketplace.Modules.Requests.BusinessObjects;
using Marketplace.Modules.Requests.Configuration;
using Marketplace.Modules.Requests.DataAccess;
using Marketplace.Modules.Requests.DataObjects;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Requests.Managers;

/// <summary>
/// Requests as an invited provider uses them ("opportunities"). Only owners act for the
/// business; a provider sees a request only if it was invited to it.
/// </summary>
public interface IOpportunityManager
{
    Task<IReadOnlyList<OpportunityView>> ListAsync(Guid providerId, CancellationToken cancellationToken);
    Task<OpportunityView> GetAsync(Guid providerId, Guid requestId, CancellationToken cancellationToken);
    Task<OpportunityView> DismissAsync(Guid providerId, Guid requestId, CancellationToken cancellationToken);
    Task<OpportunityView> SubmitOfferAsync(Guid providerId, Guid requestId, NewOffer input, CancellationToken cancellationToken);
    /// <summary>Takes back an offer nobody has accepted yet. An accepted offer cannot be changed.</summary>
    Task<OpportunityView> WithdrawOfferAsync(Guid providerId, Guid offerId, CancellationToken cancellationToken);
}

internal sealed class OpportunityManager(
    IRequestStore store, IServiceCatalog catalog, IProviderDirectory providers, IPayoutManager payouts, IPricingManager pricing,
    ICurrentActor actor, IAuditLog audit, IOutbox outbox, IOptions<RequestsOptions> options, TimeProvider clock) : IOpportunityManager
{
    private const int MaxListSize = 100;
    private static readonly TimeSpan History = TimeSpan.FromDays(90);

    public async Task<IReadOnlyList<OpportunityView>> ListAsync(Guid providerId, CancellationToken cancellationToken)
    {
        Require(providerId, forWrite: false);
        var now = clock.GetUtcNow();
        var aggregates = await store.ListByProviderAsync(providerId, now - History, MaxListSize, cancellationToken);
        var changed = false;
        foreach (var aggregate in aggregates) changed |= RequestLifecycle.Settle(aggregate, now);
        if (changed) await store.TrySaveAsync(cancellationToken);

        var services = await ServicesByCategoryAsync(providerId, [.. aggregates.Select(a => a.Request.CategoryId).Distinct()], cancellationToken);
        return [.. aggregates
            .Select(a => ToView(a, providerId, services.GetValueOrDefault(a.Request.CategoryId, [])))
            // What can still be acted on, and what the provider has a stake in; the rest is noise.
            .Where(view => view.Offer is not null || (view.CanOffer && !view.Dismissed))];
    }

    public async Task<OpportunityView> GetAsync(Guid providerId, Guid requestId, CancellationToken cancellationToken)
    {
        Require(providerId, forWrite: false);
        var aggregate = await OpenAsync(providerId, requestId, cancellationToken);
        if (RequestLifecycle.Settle(aggregate, clock.GetUtcNow())) await store.TrySaveAsync(cancellationToken);
        return await ToViewAsync(aggregate, providerId, cancellationToken);
    }

    public async Task<OpportunityView> DismissAsync(Guid providerId, Guid requestId, CancellationToken cancellationToken)
    {
        Require(providerId, forWrite: true);
        var aggregate = await OpenAsync(providerId, requestId, cancellationToken);
        if (aggregate.Offers.Any(o => o.ProviderId == providerId && RequestRules.IsLive(o.Status)))
            throw Errors.Conflict("You have an offer on this request. Withdraw it first.", RequestErrorCodes.AlreadySent);
        aggregate.Matches.First(m => m.ProviderId == providerId).Status = MatchStatus.Dismissed;
        await store.SaveAsync(cancellationToken);
        return await ToViewAsync(aggregate, providerId, cancellationToken);
    }

    public async Task<OpportunityView> SubmitOfferAsync(Guid providerId, Guid requestId, NewOffer input, CancellationToken cancellationToken)
    {
        Require(providerId, forWrite: true);
        var aggregate = await OpenAsync(providerId, requestId, cancellationToken);
        var (request, offers, matches) = aggregate;
        var now = clock.GetUtcNow();
        RequestLifecycle.Settle(aggregate, now);
        if (!RequestRules.IsOpen(request.Status))
            throw Errors.Conflict(request.Status == RequestStatus.Accepted ? "The customer has accepted another offer." : "This request is closed.",
                RequestErrorCodes.NotOpen);
        if (offers.Any(o => o.ProviderId == providerId && RequestRules.IsLive(o.Status)))
            throw Errors.Conflict("You have already sent an offer for this request. Withdraw it to send a different one.", RequestErrorCodes.AlreadySent);

        var provider = await providers.FindAsync(providerId, cancellationToken);
        if (provider is not { IsActive: true }) throw Errors.Conflict("Your business is not publicly listed, so it cannot send offers.", RequestErrorCodes.NotReady);
        // An accepted offer is booked and paid online, so the business must be able to take payments.
        if (!await payouts.IsReadyAsync(providerId, cancellationToken))
            throw Errors.Conflict("Set up payouts on your calendar page before sending offers, so customers can book and pay.", RequestErrorCodes.NotReady);

        var errors = new ValidationErrors();
        RequestRules.Validate(input, now, options.Value.MaxOfferValidDays, errors);
        var services = (await ServicesByCategoryAsync(providerId, [request.CategoryId], cancellationToken)).GetValueOrDefault(request.CategoryId, []);
        var service = services.FirstOrDefault(s => s.Id == input.ServiceId);
        if (input.ServiceId is not null && service is null) errors.Add("serviceId", "Choose one of your published services of this kind.");
        if (input.Amount is { } amount) pricing.Stated(amount, "Offer", "amount", errors);
        errors.ThrowIfAny();

        var offer = new Offer
        {
            Id = Guid.CreateVersion7(), RequestId = request.Id, ProviderId = providerId, ServiceId = service!.Id, ServiceName = service.Name,
            ProviderName = provider.DisplayName, Amount = input.Amount!.Value, Currency = pricing.Currency,
            DurationMinutes = input.DurationMinutes ?? service.DurationMinutes, Included = input.Included!.Trim(),
            Exclusions = string.IsNullOrWhiteSpace(input.Exclusions) ? null : input.Exclusions.Trim(),
            ValidUntilUtc = input.ValidUntilUtc!.Value.ToUniversalTime(), Status = OfferStatus.Sent,
            CreatedByUserId = actor.UserId ?? Guid.Empty, CreatedAtUtc = now, UpdatedAtUtc = now,
        };
        store.Add(offer);
        offers.Add(offer);
        // Offering shows interest again, whatever was said before.
        matches.First(m => m.ProviderId == providerId).Status = MatchStatus.Invited;
        RequestLifecycle.Settle(aggregate, now);
        audit.Record("offer.submitted", "Offer", offer.Id.ToString(), data: new { request.Id, providerId, offer.Amount });
        outbox.Enqueue(RequestEvents.OfferSubmitted, new
        {
            requestId = request.Id, offerId = offer.Id, consumerUserId = request.ConsumerUserId, reference = RequestRules.Reference(request.Id),
            categoryName = request.CategoryName, providerName = offer.ProviderName, amount = offer.Amount, currency = offer.Currency,
        });
        if (!await store.TrySaveAsync(cancellationToken))
            throw Errors.Conflict("This request changed while you were writing. Reload and try again.", RequestErrorCodes.AlreadySent);
        return ToView(aggregate, providerId, services);
    }

    public async Task<OpportunityView> WithdrawOfferAsync(Guid providerId, Guid offerId, CancellationToken cancellationToken)
    {
        Require(providerId, forWrite: true);
        var found = await store.FindOfferAsync(offerId, cancellationToken);
        if (found is null || found.ProviderId != providerId) throw Errors.NotFound("Offer not found.");
        var aggregate = await OpenAsync(providerId, found.RequestId, cancellationToken);
        var offer = aggregate.Offers.First(o => o.Id == offerId);
        var now = clock.GetUtcNow();
        RequestLifecycle.Settle(aggregate, now);
        if (offer.Status == OfferStatus.Withdrawn) return await ToViewAsync(aggregate, providerId, cancellationToken);
        if (offer.Status != OfferStatus.Sent)
            throw Errors.Conflict(offer.Status == OfferStatus.Accepted ? "The customer accepted this offer, so it can no longer be changed." : "This offer is already closed.",
                RequestErrorCodes.OfferNotAvailable);
        (offer.Status, offer.UpdatedAtUtc) = (OfferStatus.Withdrawn, now);
        RequestLifecycle.Settle(aggregate, now);
        audit.Record("offer.withdrawn", "Offer", offer.Id.ToString());
        if (!await store.TrySaveAsync(cancellationToken)) throw Errors.Stale();
        return await ToViewAsync(aggregate, providerId, cancellationToken);
    }

    // ---- helpers ---------------------------------------------------------------------------

    private void Require(Guid providerId, bool forWrite)
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        if (!actor.HasProviderRole(providerId, ProviderRole.Owner) && !(forWrite ? actor.CanWriteAllTenants : actor.CanReadAllTenants)) throw Errors.Forbidden();
    }

    /// <summary>A request this provider was invited to; "not found" for any other.</summary>
    private async Task<RequestAggregate> OpenAsync(Guid providerId, Guid requestId, CancellationToken cancellationToken)
    {
        var aggregate = await store.FindAsync(requestId, cancellationToken);
        if (aggregate is null || aggregate.Matches.All(m => m.ProviderId != providerId)) throw Errors.NotFound("Request not found.");
        return aggregate;
    }

    private async Task<Dictionary<Guid, List<OfferableService>>> ServicesByCategoryAsync(Guid providerId, IReadOnlyCollection<Guid> categoryIds, CancellationToken cancellationToken)
    {
        var result = new Dictionary<Guid, List<OfferableService>>();
        foreach (var categoryId in categoryIds)
            result[categoryId] = [.. (await catalog.ListPublishedInCategoryAsync(categoryId, [providerId], cancellationToken))
                .OrderBy(s => s.Name).Select(s => new OfferableService(s.Id, s.Name, s.DurationMinutes))];
        return result;
    }

    private async Task<OpportunityView> ToViewAsync(RequestAggregate aggregate, Guid providerId, CancellationToken cancellationToken) =>
        ToView(aggregate, providerId,
            (await ServicesByCategoryAsync(providerId, [aggregate.Request.CategoryId], cancellationToken)).GetValueOrDefault(aggregate.Request.CategoryId, []));

    private static OpportunityView ToView(RequestAggregate aggregate, Guid providerId, IReadOnlyList<OfferableService> services)
    {
        var (request, offers, matches) = aggregate;
        var match = matches.First(m => m.ProviderId == providerId);
        // The provider's live offer if there is one, otherwise their most recent.
        var own = offers.Where(o => o.ProviderId == providerId).OrderByDescending(o => RequestRules.IsLive(o.Status)).ThenByDescending(o => o.CreatedAtUtc).FirstOrDefault();
        var canOffer = RequestRules.IsOpen(request.Status) && (own is null || !RequestRules.IsLive(own.Status));
        // What other providers offered, and who asked, stay out of this view.
        return new OpportunityView(
            request.Id, RequestRules.Reference(request.Id), request.Status, request.CategoryName, request.Description,
            request.PostalCode, request.City, request.Region, request.PreferredDate, request.BudgetMin, request.BudgetMax, request.Currency,
            match.MatchedAtUtc, request.ExpiresAtUtc, match.Status == MatchStatus.Dismissed, canOffer,
            own is null ? null : new OwnOfferView(own.Id, own.ServiceId, own.ServiceName, own.Amount, own.Currency, own.DurationMinutes,
                own.Included, own.Exclusions, own.ValidUntilUtc, own.Status, own.CreatedAtUtc),
            services);
    }
}
