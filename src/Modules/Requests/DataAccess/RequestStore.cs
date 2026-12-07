using Marketplace.Modules.Requests.BusinessObjects;
using Marketplace.Modules.Requests.DataObjects;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Marketplace.Modules.Requests.DataAccess;

/// <summary>A request with everything that decides its state.</summary>
public sealed record RequestAggregate(ServiceRequest Request, List<Offer> Offers, List<RequestMatch> Matches);

public interface IRequestStore
{
    /// <summary>Tracked: the caller may change and save it.</summary>
    Task<RequestAggregate?> FindAsync(Guid requestId, CancellationToken cancellationToken);
    Task<Offer?> FindOfferAsync(Guid offerId, CancellationToken cancellationToken);
    Task<Offer?> FindOfferByQuoteAsync(Guid quoteId, CancellationToken cancellationToken);
    Task<IReadOnlyList<RequestAggregate>> ListByConsumerAsync(Guid consumerUserId, int limit, CancellationToken cancellationToken);
    /// <summary>Requests of every consumer, newest first. Not tracked: for reading only.</summary>
    Task<IReadOnlyList<RequestAggregate>> ListForStaffAsync(RequestStatus? status, int limit, CancellationToken cancellationToken);
    /// <summary>Requests a provider was invited to, newest invitation first.</summary>
    Task<IReadOnlyList<RequestAggregate>> ListByProviderAsync(Guid providerId, DateTimeOffset since, int limit, CancellationToken cancellationToken);
    Task<int> CountOpenAsync(Guid consumerUserId, DateTimeOffset now, CancellationToken cancellationToken);
    /// <summary>Requests whose stored state is out of date: past their deadline, or with an accepted offer that ran out.</summary>
    Task<IReadOnlyList<Guid>> ListOverdueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken);
    /// <summary>Requests without any offer for which providers were last looked for before <paramref name="lookedBefore"/>.</summary>
    Task<IReadOnlyList<Guid>> ListUnansweredAsync(DateTimeOffset now, DateTimeOffset lookedBefore, int limit, CancellationToken cancellationToken);
    void Add(ServiceRequest request);
    void Add(RequestMatch match);
    void Add(Offer offer);
    /// <summary>Uses the unit of work's open transaction, or starts one.</summary>
    Task<IDbContextTransaction?> BeginTransactionAsync(CancellationToken cancellationToken);
    /// <summary>Saves; false when someone else changed the same request or offer first, or a uniqueness rule was hit.</summary>
    Task<bool> TrySaveAsync(CancellationToken cancellationToken);
    Task SaveAsync(CancellationToken cancellationToken);
}

internal sealed class RequestStore(IMarketplaceDb db) : IRequestStore
{
    private static readonly RequestStatus[] Collecting = [RequestStatus.Open, RequestStatus.Matched, RequestStatus.OffersReceived];

    public async Task<RequestAggregate?> FindAsync(Guid requestId, CancellationToken cancellationToken)
    {
        var request = await db.Set<ServiceRequest>().FirstOrDefaultAsync(r => r.Id == requestId, cancellationToken);
        return request is null ? null : (await LoadAsync([request], cancellationToken))[0];
    }

    public Task<Offer?> FindOfferAsync(Guid offerId, CancellationToken cancellationToken) =>
        db.Set<Offer>().AsNoTracking().FirstOrDefaultAsync(o => o.Id == offerId, cancellationToken);

    public Task<Offer?> FindOfferByQuoteAsync(Guid quoteId, CancellationToken cancellationToken) =>
        db.Set<Offer>().AsNoTracking().FirstOrDefaultAsync(o => o.QuoteId == quoteId, cancellationToken);

    public async Task<IReadOnlyList<RequestAggregate>> ListByConsumerAsync(Guid consumerUserId, int limit, CancellationToken cancellationToken) =>
        await LoadAsync(await db.Set<ServiceRequest>().Where(r => r.ConsumerUserId == consumerUserId)
            .OrderByDescending(r => r.CreatedAtUtc).Take(limit).ToListAsync(cancellationToken), cancellationToken);

    public async Task<IReadOnlyList<RequestAggregate>> ListForStaffAsync(RequestStatus? status, int limit, CancellationToken cancellationToken)
    {
        var requests = db.Set<ServiceRequest>().AsNoTracking();
        if (status is { } wanted) requests = requests.Where(r => r.Status == wanted);
        return await LoadAsync(await requests.OrderByDescending(r => r.CreatedAtUtc).Take(limit).ToListAsync(cancellationToken), cancellationToken);
    }

    public async Task<IReadOnlyList<RequestAggregate>> ListByProviderAsync(Guid providerId, DateTimeOffset since, int limit, CancellationToken cancellationToken)
    {
        var ids = await db.Set<RequestMatch>().Where(m => m.ProviderId == providerId && m.MatchedAtUtc >= since)
            .OrderByDescending(m => m.MatchedAtUtc).Select(m => m.RequestId).Take(limit).ToListAsync(cancellationToken);
        var requests = await db.Set<ServiceRequest>().Where(r => ids.Contains(r.Id)).ToListAsync(cancellationToken);
        return [.. (await LoadAsync(requests, cancellationToken)).OrderBy(a => ids.IndexOf(a.Request.Id))];
    }

    public Task<int> CountOpenAsync(Guid consumerUserId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.Set<ServiceRequest>().CountAsync(r => r.ConsumerUserId == consumerUserId && Collecting.Contains(r.Status) && r.ExpiresAtUtc > now, cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListOverdueAsync(DateTimeOffset now, int limit, CancellationToken cancellationToken) =>
        await db.Set<ServiceRequest>()
            .Where(r => (Collecting.Contains(r.Status) && r.ExpiresAtUtc <= now)
                        || (r.Status == RequestStatus.Accepted
                            && db.Set<Offer>().Any(o => o.Id == r.AcceptedOfferId && o.ValidUntilUtc <= now)))
            .OrderBy(r => r.ExpiresAtUtc).Select(r => r.Id).Take(limit).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> ListUnansweredAsync(DateTimeOffset now, DateTimeOffset lookedBefore, int limit, CancellationToken cancellationToken) =>
        await db.Set<ServiceRequest>()
            .Where(r => (r.Status == RequestStatus.Open || r.Status == RequestStatus.Matched) && r.ExpiresAtUtc > now
                        && (r.LastMatchedAtUtc == null || r.LastMatchedAtUtc <= lookedBefore))
            .OrderBy(r => r.LastMatchedAtUtc).Select(r => r.Id).Take(limit).ToListAsync(cancellationToken);

    public void Add(ServiceRequest request) => db.Set<ServiceRequest>().Add(request);

    public void Add(RequestMatch match) => db.Set<RequestMatch>().Add(match);

    public void Add(Offer offer) => db.Set<Offer>().Add(offer);

    public async Task<IDbContextTransaction?> BeginTransactionAsync(CancellationToken cancellationToken) =>
        db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(cancellationToken) : null;

    public async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException || db.IsUniqueViolation(exception))
        {
            return false;
        }
    }

    public Task SaveAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    private async Task<List<RequestAggregate>> LoadAsync(List<ServiceRequest> requests, CancellationToken cancellationToken)
    {
        if (requests.Count == 0) return [];
        var ids = requests.Select(r => r.Id).ToList();
        var offers = await db.Set<Offer>().Where(o => ids.Contains(o.RequestId)).OrderBy(o => o.CreatedAtUtc).ToListAsync(cancellationToken);
        var matches = await db.Set<RequestMatch>().Where(m => ids.Contains(m.RequestId)).ToListAsync(cancellationToken);
        return [.. requests.Select(r => new RequestAggregate(r, [.. offers.Where(o => o.RequestId == r.Id)], [.. matches.Where(m => m.RequestId == r.Id)]))];
    }
}
