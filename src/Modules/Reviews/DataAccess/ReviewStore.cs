using Marketplace.Modules.Reviews.BusinessObjects;
using Marketplace.Modules.Reviews.DataObjects;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Modules.Reviews.DataAccess;

public interface IReviewStore
{
    Task<Review?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<Review?> FindByBookingAsync(Guid bookingId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Review>> ListPublishedAsync(Guid providerId, int limit, CancellationToken cancellationToken);
    Task<IReadOnlyList<Review>> ListForStaffAsync(ReviewStatus? status, int limit, CancellationToken cancellationToken);
    /// <summary>Per provider, the sum and the number of published ratings.</summary>
    Task<IReadOnlyDictionary<Guid, (long Total, int Count)>> SumPublishedAsync(IReadOnlyCollection<Guid> providerIds, CancellationToken cancellationToken);
    void Add(Review review);
    /// <summary>Saves; false when the booking was reviewed meanwhile.</summary>
    Task<bool> TrySaveAsync(CancellationToken cancellationToken);
}

internal sealed class ReviewStore(IMarketplaceDb db) : IReviewStore
{
    public Task<Review?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Review>().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task<Review?> FindByBookingAsync(Guid bookingId, CancellationToken cancellationToken) =>
        db.Set<Review>().AsNoTracking().FirstOrDefaultAsync(r => r.BookingId == bookingId, cancellationToken);

    public async Task<IReadOnlyList<Review>> ListPublishedAsync(Guid providerId, int limit, CancellationToken cancellationToken) =>
        await db.Set<Review>().AsNoTracking().Where(r => r.ProviderId == providerId && r.Status == ReviewStatus.Published)
            .OrderByDescending(r => r.CreatedAtUtc).Take(limit).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Review>> ListForStaffAsync(ReviewStatus? status, int limit, CancellationToken cancellationToken)
    {
        var reviews = db.Set<Review>().AsNoTracking();
        if (status is { } wanted) reviews = reviews.Where(r => r.Status == wanted);
        return await reviews.OrderByDescending(r => r.CreatedAtUtc).Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<Guid, (long Total, int Count)>> SumPublishedAsync(IReadOnlyCollection<Guid> providerIds, CancellationToken cancellationToken)
    {
        if (providerIds.Count == 0) return new Dictionary<Guid, (long, int)>();
        var sums = await db.Set<Review>().AsNoTracking().Where(r => providerIds.Contains(r.ProviderId) && r.Status == ReviewStatus.Published)
            .GroupBy(r => r.ProviderId).Select(g => new { ProviderId = g.Key, Total = g.Sum(r => (long)r.Rating), Count = g.Count() })
            .ToListAsync(cancellationToken);
        return sums.ToDictionary(s => s.ProviderId, s => (s.Total, s.Count));
    }

    public void Add(Review review) => db.Set<Review>().Add(review);

    public async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (db.IsUniqueViolation(exception))
        {
            return false;
        }
    }
}
