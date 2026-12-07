using Marketplace.Modules.Catalog.Managers;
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

/// <summary>Requests as the consumer who makes them uses them.</summary>
public interface IRequestManager
{
    /// <summary>Publishes a request and invites the first qualified providers.</summary>
    Task<RequestView> CreateAsync(NewRequest input, CancellationToken cancellationToken);
    Task<IReadOnlyList<RequestView>> ListMineAsync(CancellationToken cancellationToken);
    /// <summary>Requests of every consumer, newest first, for platform staff. Read-only.</summary>
    Task<IReadOnlyList<RequestView>> ListForStaffAsync(RequestStatus? status, int? limit, CancellationToken cancellationToken);
    /// <summary>Readable by the consumer who asked and by platform staff; "not found" for everyone else.</summary>
    Task<RequestView> GetAsync(Guid requestId, CancellationToken cancellationToken);
    /// <summary>Before an offer is accepted, the consumer may take the request back.</summary>
    Task<RequestView> WithdrawAsync(Guid requestId, CancellationToken cancellationToken);
    /// <summary>
    /// Accepts one offer and freezes its price as a quote to book with. A request has at most
    /// one accepted offer; accepting the same offer again returns the same quote.
    /// </summary>
    Task<RequestView> AcceptOfferAsync(Guid offerId, CancellationToken cancellationToken);
    Task<RequestView> DeclineOfferAsync(Guid offerId, CancellationToken cancellationToken);
    /// <summary>Lets go of the accepted offer before it is booked, so another offer can be accepted.</summary>
    Task<RequestView> ReleaseOfferAsync(Guid offerId, CancellationToken cancellationToken);
}

internal sealed class RequestManager(
    IRequestStore store, RequestMatcher matcher, IServiceCatalog catalog, IProviderLocator locator, IProviderDirectory providers,
    IServiceOfferManager serviceOffers, IPricingManager pricing, ICurrentActor actor, IAuditLog audit, IOutbox outbox,
    IOptions<RequestsOptions> options, TimeProvider clock) : IRequestManager
{
    private const int MaxListSize = 100;
    private RequestsOptions Settings => options.Value;

    public async Task<RequestView> CreateAsync(NewRequest input, CancellationToken cancellationToken)
    {
        var userId = RequireUser();
        var now = clock.GetUtcNow();
        var errors = new ValidationErrors();
        RequestRules.Validate(input, DateOnly.FromDateTime(now.UtcDateTime), errors);
        var category = input.CategoryId is { } categoryId ? await catalog.FindOpenCategoryAsync(categoryId, cancellationToken) : null;
        if (input.CategoryId is not null && category is null) errors.Add("categoryId", "Choose a service that is open for requests.");
        var place = string.IsNullOrWhiteSpace(input.Location) ? null : await locator.FindPlaceAsync(input.Location, cancellationToken);
        if (!string.IsNullOrWhiteSpace(input.Location) && place is null) errors.Add("location", "We don't recognise that ZIP code or city yet.");
        errors.ThrowIfAny();

        if (await store.CountOpenAsync(userId, now, cancellationToken) >= Settings.MaxOpenPerConsumer)
            throw Errors.Conflict($"You already have {Settings.MaxOpenPerConsumer} open requests. Withdraw one, or wait for offers, before posting another.",
                RequestErrorCodes.TooManyOpen);

        var request = new ServiceRequest
        {
            Id = Guid.CreateVersion7(), ConsumerUserId = userId, CategoryId = category!.Id, CategoryName = category.Name,
            Description = input.Description!.Trim(), PostalCode = place!.PostalCode, City = place.City, Region = place.Region,
            CountryCode = place.CountryCode, Latitude = place.Latitude, Longitude = place.Longitude,
            PreferredDate = input.PreferredDate, BudgetMin = input.BudgetMin, BudgetMax = input.BudgetMax, Currency = pricing.Currency,
            Status = RequestStatus.Open, CreatedAtUtc = now, UpdatedAtUtc = now, ExpiresAtUtc = now.AddDays(Settings.OpenDays),
        };
        store.Add(request);
        var aggregate = new RequestAggregate(request, [], []);
        var invited = await matcher.InviteAsync(aggregate, Math.Min(Settings.InitialMatchCount, Settings.MaxMatchCount), cancellationToken);
        RequestLifecycle.Settle(aggregate, now);
        audit.Record("request.published", "Request", request.Id.ToString(), data: new { request.CategoryId, request.PostalCode, invited = invited.Count });
        await store.SaveAsync(cancellationToken);
        return await ToViewAsync(aggregate, cancellationToken);
    }

    public async Task<IReadOnlyList<RequestView>> ListMineAsync(CancellationToken cancellationToken)
    {
        var userId = RequireUser();
        var now = clock.GetUtcNow();
        var aggregates = await store.ListByConsumerAsync(userId, MaxListSize, cancellationToken);
        var changed = false;
        foreach (var aggregate in aggregates) changed |= RequestLifecycle.Settle(aggregate, now);
        // Losing a race here only means someone else has just recorded the same thing.
        if (changed) await store.TrySaveAsync(cancellationToken);
        var views = new List<RequestView>();
        foreach (var aggregate in aggregates) views.Add(await ToViewAsync(aggregate, cancellationToken));
        return views;
    }

    public async Task<IReadOnlyList<RequestView>> ListForStaffAsync(RequestStatus? status, int? limit, CancellationToken cancellationToken)
    {
        RequireUser();
        if (actor.PlatformRole is not (PlatformRole.Admin or PlatformRole.Support)) throw Errors.Forbidden();
        if (status is { } wanted && !Enum.IsDefined(wanted)) throw Errors.Invalid("status", "Unknown status.");
        var aggregates = await store.ListForStaffAsync(status, Math.Clamp(limit ?? 50, 1, MaxListSize), cancellationToken);
        // Shown as they read now; recording that is left to the request's own people and the sweep.
        var now = clock.GetUtcNow();
        foreach (var aggregate in aggregates) RequestLifecycle.Settle(aggregate, now);
        var views = new List<RequestView>();
        foreach (var aggregate in aggregates) views.Add(await ToViewAsync(aggregate, cancellationToken));
        return views;
    }

    public async Task<RequestView> GetAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var aggregate = await OpenAsync(requestId, forWrite: false, cancellationToken);
        return await ToViewAsync(aggregate, cancellationToken);
    }

    public async Task<RequestView> WithdrawAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var aggregate = await OpenAsync(requestId, forWrite: true, cancellationToken);
        var (request, offers, _) = aggregate;
        if (request.Status == RequestStatus.Withdrawn) return await ToViewAsync(aggregate, cancellationToken);
        if (!RequestRules.IsOpen(request.Status))
            throw Errors.Conflict(request.Status == RequestStatus.Accepted
                ? "You have accepted an offer. Release it first if you no longer want it."
                : "This request is closed.", RequestErrorCodes.NotOpen);

        var now = clock.GetUtcNow();
        var closed = offers.Where(o => o.Status == OfferStatus.Sent).ToList();
        foreach (var offer in closed) (offer.Status, offer.UpdatedAtUtc) = (OfferStatus.Closed, now);
        (request.Status, request.UpdatedAtUtc) = (RequestStatus.Withdrawn, now);
        audit.Record("request.withdrawn", "Request", request.Id.ToString());
        AnnounceClosed(request, closed, "withdrawn");
        if (!await store.TrySaveAsync(cancellationToken)) throw Errors.Stale();
        return await ToViewAsync(aggregate, cancellationToken);
    }

    public async Task<RequestView> AcceptOfferAsync(Guid offerId, CancellationToken cancellationToken)
    {
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);
        var (aggregate, offer) = await OpenOfferAsync(offerId, cancellationToken);
        var request = aggregate.Request;
        var now = clock.GetUtcNow();

        // Pressing the button twice, or coming back to it, gives the same accepted offer and price.
        if (offer.Status == OfferStatus.Accepted && request.AcceptedOfferId == offer.Id && offer.QuoteId is not null)
            return await ToViewAsync(aggregate, cancellationToken);
        if (request.Status == RequestStatus.Accepted)
            throw Errors.Conflict("You have already accepted another offer. Release it first to choose this one.", RequestErrorCodes.AlreadyAccepted);
        if (!RequestRules.IsOpen(request.Status)) throw Errors.Conflict("This request is closed.", RequestErrorCodes.NotOpen);
        if (offer.Status != OfferStatus.Sent) throw Errors.Conflict("This offer is no longer available.", RequestErrorCodes.OfferNotAvailable);

        (offer.Status, offer.UpdatedAtUtc) = (OfferStatus.Accepted, now);
        (request.Status, request.AcceptedOfferId, request.UpdatedAtUtc) = (RequestStatus.Accepted, offer.Id, now);
        // The unique index decides a race between two acceptances: exactly one of them gets here.
        if (!await store.TrySaveAsync(cancellationToken))
            throw Errors.Conflict("Another offer was accepted at the same moment. Reload to see which.", RequestErrorCodes.AlreadyAccepted);

        // An offer accepted before and then released keeps the price frozen the first time.
        if (offer.QuoteId is null)
        {
            var quote = await serviceOffers.QuoteAgreedPriceAsync(new AgreedPrice(
                offer.Id, offer.ServiceId, offer.Amount, offer.DurationMinutes, request.Description, offer.Included, offer.Exclusions,
                request.PostalCode, request.City, request.Region, offer.ValidUntilUtc), cancellationToken);
            offer.QuoteId = quote.Id;
        }
        audit.Record("offer.accepted", "Offer", offer.Id.ToString(), data: new { request.Id, offer.ProviderId, offer.Amount });
        outbox.Enqueue(RequestEvents.OfferAccepted, new
        {
            requestId = request.Id, offerId = offer.Id, providerId = offer.ProviderId, reference = RequestRules.Reference(request.Id),
            categoryName = request.CategoryName,
        });
        await store.SaveAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return await ToViewAsync(aggregate, cancellationToken);
    }

    public async Task<RequestView> DeclineOfferAsync(Guid offerId, CancellationToken cancellationToken)
    {
        var (aggregate, offer) = await OpenOfferAsync(offerId, cancellationToken);
        if (offer.Status == OfferStatus.Declined) return await ToViewAsync(aggregate, cancellationToken);
        if (offer.Status != OfferStatus.Sent)
            throw Errors.Conflict(offer.Status == OfferStatus.Accepted ? "You accepted this offer. Release it if you no longer want it." : "This offer is no longer available.",
                RequestErrorCodes.OfferNotAvailable);
        var now = clock.GetUtcNow();
        (offer.Status, offer.UpdatedAtUtc) = (OfferStatus.Declined, now);
        RequestLifecycle.Settle(aggregate, now);
        audit.Record("offer.declined", "Offer", offer.Id.ToString());
        if (!await store.TrySaveAsync(cancellationToken)) throw Errors.Stale();
        return await ToViewAsync(aggregate, cancellationToken);
    }

    public async Task<RequestView> ReleaseOfferAsync(Guid offerId, CancellationToken cancellationToken)
    {
        var (aggregate, offer) = await OpenOfferAsync(offerId, cancellationToken);
        var request = aggregate.Request;
        if (request.Status != RequestStatus.Accepted || request.AcceptedOfferId != offer.Id || offer.Status != OfferStatus.Accepted)
            throw Errors.Conflict(request.Status == RequestStatus.Booked ? "This offer is already booked. Cancel the booking instead." : "This offer is not the one you accepted.",
                RequestErrorCodes.OfferNotAvailable);
        var now = clock.GetUtcNow();
        // It goes back among the offers, still valid until its own date.
        (offer.Status, offer.UpdatedAtUtc) = (OfferStatus.Sent, now);
        (request.Status, request.AcceptedOfferId, request.UpdatedAtUtc) = (RequestStatus.OffersReceived, null, now);
        RequestLifecycle.Settle(aggregate, now);
        audit.Record("offer.released", "Offer", offer.Id.ToString());
        if (!await store.TrySaveAsync(cancellationToken)) throw Errors.Stale();
        return await ToViewAsync(aggregate, cancellationToken);
    }

    // ---- helpers ---------------------------------------------------------------------------

    private Guid RequireUser() => actor.UserId ?? throw Errors.Unauthenticated();

    /// <summary>Loads a request the caller may see, brought up to date with the clock.</summary>
    private async Task<RequestAggregate> OpenAsync(Guid requestId, bool forWrite, CancellationToken cancellationToken)
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        var aggregate = await store.FindAsync(requestId, cancellationToken);
        var isOwner = aggregate?.Request.ConsumerUserId == actor.UserId;
        // "Not found" either way, so other people's requests cannot be probed.
        if (aggregate is null || !(isOwner || (!forWrite && actor.CanReadAllTenants))) throw Errors.NotFound("Request not found.");
        if (RequestLifecycle.Settle(aggregate, clock.GetUtcNow()) && !forWrite) await store.TrySaveAsync(cancellationToken);
        return aggregate;
    }

    private async Task<(RequestAggregate Aggregate, Offer Offer)> OpenOfferAsync(Guid offerId, CancellationToken cancellationToken)
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        var found = await store.FindOfferAsync(offerId, cancellationToken) ?? throw Errors.NotFound("Offer not found.");
        var aggregate = await OpenAsync(found.RequestId, forWrite: true, cancellationToken);
        return (aggregate, aggregate.Offers.First(o => o.Id == offerId));
    }

    private void AnnounceClosed(ServiceRequest request, IReadOnlyCollection<Offer> closed, string reason)
    {
        if (closed.Count == 0) return;
        outbox.Enqueue(RequestEvents.OffersClosed, new
        {
            requestId = request.Id, reference = RequestRules.Reference(request.Id), categoryName = request.CategoryName, reason,
            providerIds = closed.Select(o => o.ProviderId).Distinct().ToArray(),
        });
    }

    private async Task<RequestView> ToViewAsync(RequestAggregate aggregate, CancellationToken cancellationToken)
    {
        var (request, offers, matches) = aggregate;
        var slugs = new Dictionary<Guid, string?>();
        foreach (var providerId in offers.Select(o => o.ProviderId).Distinct())
            slugs[providerId] = await providers.FindAsync(providerId, cancellationToken) is { IsActive: true } provider ? provider.Slug : null;

        return new RequestView(
            request.Id, RequestRules.Reference(request.Id), request.Status, request.CategoryId, request.CategoryName, request.Description,
            request.PostalCode, request.City, request.Region, request.PreferredDate, request.BudgetMin, request.BudgetMax, request.Currency,
            request.CreatedAtUtc, request.ExpiresAtUtc, matches.Count, RequestRules.IsOpen(request.Status),
            // A withdrawn offer was never the consumer's to consider again, so it is not listed.
            [.. offers.Where(o => o.Status != OfferStatus.Withdrawn).Select(o => new OfferView(
                o.Id, o.RequestId, o.ProviderId, o.ProviderName, slugs[o.ProviderId], o.ServiceId, o.ServiceName, o.Amount, o.Currency,
                o.DurationMinutes, o.Included, o.Exclusions, o.ValidUntilUtc, o.Status, o.CreatedAtUtc,
                o.Status == OfferStatus.Accepted ? o.QuoteId : null))]);
    }
}
