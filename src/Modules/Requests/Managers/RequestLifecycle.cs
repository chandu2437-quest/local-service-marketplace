using Marketplace.Modules.Requests.BusinessObjects;
using Marketplace.Modules.Requests.Configuration;
using Marketplace.Modules.Requests.DataAccess;
using Marketplace.Modules.Requests.DataObjects;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Requests.Managers;

/// <summary>
/// Brings a request and its offers up to date with the clock. Deadlines are not enforced by
/// a timer: whoever reads or changes a request settles it first, and a background sweep
/// settles the ones nobody looks at.
/// </summary>
internal static class RequestLifecycle
{
    /// <summary>Returns true when something changed and must be saved.</summary>
    public static bool Settle(RequestAggregate aggregate, DateTimeOffset now)
    {
        var (request, offers, matches) = aggregate;
        var changed = false;

        void Move(Offer offer, OfferStatus status)
        {
            offer.Status = status;
            offer.UpdatedAtUtc = now;
            changed = true;
        }

        void MoveRequest(RequestStatus status)
        {
            if (request.Status == status) return;
            request.Status = status;
            request.UpdatedAtUtc = now;
            changed = true;
        }

        foreach (var offer in offers.Where(o => o.Status == OfferStatus.Sent && o.ValidUntilUtc <= now)) Move(offer, OfferStatus.Expired);

        if (request.Status == RequestStatus.Accepted)
        {
            var accepted = offers.FirstOrDefault(o => o.Id == request.AcceptedOfferId && o.Status == OfferStatus.Accepted);
            // The accepted offer stands until its own validity runs out, even past the request's deadline.
            if (accepted is not null && accepted.ValidUntilUtc > now) return changed;
            if (accepted is not null) Move(accepted, OfferStatus.Expired);
            request.AcceptedOfferId = null;
            MoveRequest(RequestStatus.OffersReceived); // refined just below
        }

        if (!RequestRules.IsOpen(request.Status)) return changed;

        if (request.ExpiresAtUtc <= now)
        {
            foreach (var offer in offers.Where(o => o.Status == OfferStatus.Sent)) Move(offer, OfferStatus.Closed);
            MoveRequest(RequestStatus.Expired);
            return changed;
        }

        MoveRequest(offers.Any(o => o.Status == OfferStatus.Sent) ? RequestStatus.OffersReceived
            : matches.Count > 0 ? RequestStatus.Matched
            : RequestStatus.Open);
        return changed;
    }
}

/// <summary>Finds qualified providers for a request and invites them.</summary>
internal sealed class RequestMatcher(
    IRequestStore store, IProviderLocator locator, IServiceCatalog catalog, IMembershipReader memberships, IOutbox outbox, TimeProvider clock)
{
    /// <summary>
    /// Invites up to <paramref name="count"/> more providers: publicly visible, serving the
    /// request's area and with a published service of its category. The caller saves.
    /// </summary>
    public async Task<IReadOnlyList<Guid>> InviteAsync(RequestAggregate aggregate, int count, CancellationToken cancellationToken)
    {
        var request = aggregate.Request;
        var now = clock.GetUtcNow();
        request.LastMatchedAtUtc = now;
        if (count <= 0) return [];

        var place = new PlaceRef(request.City, request.Region, request.PostalCode, request.CountryCode, request.Latitude, request.Longitude);
        var serving = (await locator.ListServingAsync(place, 0, cancellationToken)).Where(p => p.InsideServiceArea).ToList();
        var offering = (await catalog.ListPublishedInCategoryAsync(request.CategoryId, [.. serving.Select(p => p.Id)], cancellationToken))
            .Select(s => s.ProviderId).ToHashSet();
        // Nobody is invited to their own request.
        var own = await memberships.GetForUserAsync(request.ConsumerUserId, cancellationToken);

        var picked = RequestRules.Pick(
            serving.Where(p => offering.Contains(p.Id) && !own.ContainsKey(p.Id)).Select(p => new MatchCandidate(p.Id, p.IsVerified, p.DistanceMeters)),
            aggregate.Matches.Select(m => m.ProviderId).ToHashSet(), count);
        if (picked.Count == 0) return picked;

        foreach (var providerId in picked)
        {
            var match = new RequestMatch { RequestId = request.Id, ProviderId = providerId, Status = MatchStatus.Invited, MatchedAtUtc = now };
            store.Add(match);
            aggregate.Matches.Add(match);
        }
        outbox.Enqueue(RequestEvents.Matched, new
        {
            requestId = request.Id, reference = RequestRules.Reference(request.Id), categoryName = request.CategoryName,
            city = request.City, region = request.Region, providerIds = picked,
        });
        return picked;
    }
}

/// <summary>Work on requests that nobody triggers: expiry and widening. Runs as the system actor.</summary>
public interface IRequestMaintenance
{
    /// <summary>Settles overdue requests and invites more providers to unanswered ones. Returns how many requests changed.</summary>
    Task<int> SweepAsync(CancellationToken cancellationToken);
}

internal sealed class RequestMaintenance(IRequestStore store, RequestMatcher matcher, IOptions<RequestsOptions> options, TimeProvider clock) : IRequestMaintenance
{
    private const int BatchSize = 100;

    public async Task<int> SweepAsync(CancellationToken cancellationToken)
    {
        var settings = options.Value;
        var now = clock.GetUtcNow();
        var changed = 0;

        foreach (var id in await store.ListOverdueAsync(now, BatchSize, cancellationToken))
        {
            if (await store.FindAsync(id, cancellationToken) is not { } aggregate || !RequestLifecycle.Settle(aggregate, now)) continue;
            // A lost race leaves this unit of work unusable; the next sweep picks the rest up.
            if (!await store.TrySaveAsync(cancellationToken)) return changed;
            changed++;
        }

        foreach (var id in await store.ListUnansweredAsync(now, now.AddHours(-settings.ExpandAfterHours), BatchSize, cancellationToken))
        {
            if (await store.FindAsync(id, cancellationToken) is not { } aggregate) continue;
            RequestLifecycle.Settle(aggregate, now);
            if (aggregate.Request.Status is not (RequestStatus.Open or RequestStatus.Matched)) continue;
            var room = settings.MaxMatchCount - aggregate.Matches.Count;
            await matcher.InviteAsync(aggregate, Math.Min(settings.InitialMatchCount, room), cancellationToken);
            RequestLifecycle.Settle(aggregate, now);
            if (!await store.TrySaveAsync(cancellationToken)) return changed;
            changed++;
        }
        return changed;
    }
}
