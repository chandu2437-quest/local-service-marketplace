using Marketplace.Modules.Bookings.BusinessObjects;
using Marketplace.Modules.Bookings.DataObjects;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Marketplace.Modules.Bookings.DataAccess;

public interface IBookingStore
{
    // ---- calendar ----
    Task<ProviderSchedule?> FindScheduleAsync(Guid providerId, CancellationToken cancellationToken);
    Task<IReadOnlyList<AvailabilityWindow>> ListWindowsAsync(Guid providerId, bool tracked, CancellationToken cancellationToken);
    Task<IReadOnlyList<TimeBlock>> ListTimeBlocksAsync(Guid providerId, DateTimeOffset endingAfterUtc, CancellationToken cancellationToken);
    Task<TimeBlock?> FindTimeBlockAsync(Guid id, CancellationToken cancellationToken);
    void Add(ProviderSchedule schedule);
    void Add(AvailabilityWindow window);
    void Remove(AvailabilityWindow window);
    void Add(TimeBlock block);
    void Remove(TimeBlock block);

    // ---- occupancy ----
    /// <summary>
    /// Serializes everything that takes or frees a provider's time. Held until the current
    /// transaction ends, so two people can never be given the same slot.
    /// </summary>
    Task LockProviderAsync(Guid providerId, CancellationToken cancellationToken);
    /// <summary>Everything occupying the provider's time between two instants: live bookings, unexpired holds and time off.</summary>
    Task<IReadOnlyList<BusyInterval>> ListBusyAsync(Guid providerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, DateTimeOffset now,
        Guid? ignoreHoldId, Guid? ignoreBookingId, CancellationToken cancellationToken);

    // ---- holds and bookings ----
    Task<Hold?> FindHoldAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Hold>> ListActiveHoldsAsync(Guid consumerUserId, Guid quoteId, CancellationToken cancellationToken);
    Task<Booking?> FindAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<Booking>> ListForConsumerAsync(Guid consumerUserId, int limit, CancellationToken cancellationToken);
    Task<IReadOnlyList<Booking>> ListForProviderAsync(Guid providerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, int limit, CancellationToken cancellationToken);
    Task<IReadOnlyList<Booking>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken);
    /// <summary>Bookings of every provider, newest first, for platform staff.</summary>
    Task<IReadOnlyList<Booking>> ListForStaffAsync(StaffBookingQuery query, DateTimeOffset now, int limit, CancellationToken cancellationToken);
    /// <summary>Bookings whose status last changed in a period, optionally of one provider. For reports.</summary>
    Task<IReadOnlyList<Booking>> ListChangedAsync(Guid? providerId, BookingStatus status, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);
    /// <summary>Paid bookings of a provider starting in a period, earliest first.</summary>
    Task<IReadOnlyList<Booking>> ListJobsAsync(Guid providerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken);
    /// <summary>How many bookings of a provider, created since a time, were paid (whatever became of them later).</summary>
    Task<int> CountBookedAsync(Guid providerId, DateTimeOffset sinceUtc, CancellationToken cancellationToken);
    Task<int> CountByStatusAsync(BookingStatus status, CancellationToken cancellationToken);
    Task<Guid?> FindIdempotentResultAsync(Guid userId, string action, string key, CancellationToken cancellationToken);
    void Add(Hold hold);
    void Add(Booking booking);
    void Add(IdempotencyRecord record);
    void SetOriginalRowVersion(Booking booking, byte[] rowVersion);

    /// <summary>Starts a transaction unless the unit of work already has one (then returns null).</summary>
    Task<IDbContextTransaction?> BeginTransactionAsync(CancellationToken cancellationToken);
    Task SaveAsync(CancellationToken cancellationToken);
}

internal sealed class BookingStore(IMarketplaceDb db) : IBookingStore
{
    private const int LockTimeoutMilliseconds = 15_000;
    /// <summary>Far more than a pilot produces in the periods reports ask for.</summary>
    private const int ReportRowLimit = 20_000;

    public Task<ProviderSchedule?> FindScheduleAsync(Guid providerId, CancellationToken cancellationToken) =>
        db.Set<ProviderSchedule>().FirstOrDefaultAsync(s => s.ProviderId == providerId, cancellationToken);

    public async Task<IReadOnlyList<AvailabilityWindow>> ListWindowsAsync(Guid providerId, bool tracked, CancellationToken cancellationToken)
    {
        var query = db.Set<AvailabilityWindow>().Where(w => w.ProviderId == providerId);
        return await (tracked ? query : query.AsNoTracking()).OrderBy(w => w.Day).ThenBy(w => w.StartMinute).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TimeBlock>> ListTimeBlocksAsync(Guid providerId, DateTimeOffset endingAfterUtc, CancellationToken cancellationToken) =>
        await db.Set<TimeBlock>().AsNoTracking().Where(b => b.ProviderId == providerId && b.EndUtc > endingAfterUtc)
            .OrderBy(b => b.StartUtc).Take(200).ToListAsync(cancellationToken);

    public Task<TimeBlock?> FindTimeBlockAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<TimeBlock>().FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

    public void Add(ProviderSchedule schedule) => db.Set<ProviderSchedule>().Add(schedule);
    public void Add(AvailabilityWindow window) => db.Set<AvailabilityWindow>().Add(window);
    public void Remove(AvailabilityWindow window) => db.Set<AvailabilityWindow>().Remove(window);
    public void Add(TimeBlock block) => db.Set<TimeBlock>().Add(block);
    public void Remove(TimeBlock block) => db.Set<TimeBlock>().Remove(block);

    public async Task LockProviderAsync(Guid providerId, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Lock the provider inside a transaction.");
        var resource = $"provider-calendar:{providerId:N}";
        // An application lock owned by the transaction: released on commit or rollback, whatever happens.
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int;
            EXEC @result = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = {LockTimeoutMilliseconds};
            IF @result < 0 THROW 51000, 'Could not lock the provider calendar.', 1;
            """, cancellationToken);
    }

    public async Task<IReadOnlyList<BusyInterval>> ListBusyAsync(Guid providerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, DateTimeOffset now,
        Guid? ignoreHoldId, Guid? ignoreBookingId, CancellationToken cancellationToken)
    {
        // An unpaid booking past its deadline and a hold past its expiry no longer occupy time,
        // even before anything marks them as expired.
        var bookings = await db.Set<Booking>().AsNoTracking()
            .Where(b => b.ProviderId == providerId && b.StartUtc < toUtc && b.EndUtc > fromUtc && b.Id != ignoreBookingId
                        && (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.InProgress
                            || (b.Status == BookingStatus.PaymentPending && b.PaymentDueAtUtc > now)))
            .Select(b => new { b.StartUtc, b.EndUtc }).ToListAsync(cancellationToken);
        var holds = await db.Set<Hold>().AsNoTracking()
            .Where(h => h.ProviderId == providerId && h.StartUtc < toUtc && h.EndUtc > fromUtc && h.Id != ignoreHoldId
                        && h.Status == HoldStatus.Active && h.ExpiresAtUtc > now)
            .Select(h => new { h.StartUtc, h.EndUtc }).ToListAsync(cancellationToken);
        var blocks = await db.Set<TimeBlock>().AsNoTracking()
            .Where(b => b.ProviderId == providerId && b.StartUtc < toUtc && b.EndUtc > fromUtc)
            .Select(b => new { b.StartUtc, b.EndUtc }).ToListAsync(cancellationToken);
        return [.. bookings.Concat(holds).Select(i => new BusyInterval(i.StartUtc, i.EndUtc, NeedsBuffer: true)),
            .. blocks.Select(i => new BusyInterval(i.StartUtc, i.EndUtc, NeedsBuffer: false))];
    }

    public Task<Hold?> FindHoldAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Hold>().FirstOrDefaultAsync(h => h.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Hold>> ListActiveHoldsAsync(Guid consumerUserId, Guid quoteId, CancellationToken cancellationToken) =>
        await db.Set<Hold>().Where(h => h.ConsumerUserId == consumerUserId && h.QuoteId == quoteId && h.Status == HoldStatus.Active).ToListAsync(cancellationToken);

    public Task<Booking?> FindAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<Booking>().FirstOrDefaultAsync(b => b.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Booking>> ListForConsumerAsync(Guid consumerUserId, int limit, CancellationToken cancellationToken) =>
        await db.Set<Booking>().AsNoTracking().Where(b => b.ConsumerUserId == consumerUserId)
            .OrderByDescending(b => b.StartUtc).Take(limit).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Booking>> ListForProviderAsync(Guid providerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, int limit, CancellationToken cancellationToken) =>
        await db.Set<Booking>().AsNoTracking().Where(b => b.ProviderId == providerId && b.StartUtc < toUtc && b.EndUtc > fromUtc)
            .OrderBy(b => b.StartUtc).Take(limit).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Booking>> GetManyAsync(IReadOnlyCollection<Guid> ids, CancellationToken cancellationToken) =>
        ids.Count == 0 ? [] : await db.Set<Booking>().AsNoTracking().Where(b => ids.Contains(b.Id)).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Booking>> ListForStaffAsync(StaffBookingQuery query, DateTimeOffset now, int limit, CancellationToken cancellationToken)
    {
        var bookings = db.Set<Booking>().AsNoTracking();
        if (query.ProviderId is { } providerId) bookings = bookings.Where(b => b.ProviderId == providerId);

        // An unpaid booking past its deadline reads as expired even before anything records it.
        bookings = query.Status switch
        {
            null => bookings,
            BookingStatus.PaymentPending => bookings.Where(b => b.Status == BookingStatus.PaymentPending && b.PaymentDueAtUtc > now),
            BookingStatus.Expired => bookings.Where(b => b.Status == BookingStatus.Expired || (b.Status == BookingStatus.PaymentPending && b.PaymentDueAtUtc <= now)),
            var status => bookings.Where(b => b.Status == status),
        };

        var notCompletedBefore = now.AddHours(-BookingRules.NotCompletedAfterHours);
        var cancelledSince = now.AddDays(-BookingRules.RecentlyCancelledDays);
        bookings = query.Attention switch
        {
            BookingAttention.AwaitingPayment => bookings.Where(b => b.Status == BookingStatus.PaymentPending && b.PaymentDueAtUtc > now),
            BookingAttention.NotStarted => bookings.Where(b => b.Status == BookingStatus.Confirmed && b.EndUtc <= now),
            BookingAttention.NotCompleted => bookings.Where(b => b.Status == BookingStatus.InProgress && b.EndUtc <= notCompletedBefore),
            BookingAttention.RecentlyCancelled => bookings.Where(b => b.Status == BookingStatus.Cancelled && b.UpdatedAtUtc >= cancelledSince),
            _ when query.AttentionOnly => bookings.Where(b =>
                (b.Status == BookingStatus.PaymentPending && b.PaymentDueAtUtc > now)
                || (b.Status == BookingStatus.Confirmed && b.EndUtc <= now)
                || (b.Status == BookingStatus.InProgress && b.EndUtc <= notCompletedBefore)
                || (b.Status == BookingStatus.Cancelled && b.UpdatedAtUtc >= cancelledSince)),
            _ => bookings,
        };

        if (!string.IsNullOrWhiteSpace(query.Search))
        {
            if (Guid.TryParse(query.Search.Trim(), out var id)) bookings = bookings.Where(b => b.Id == id);
            else if (BookingRules.ReferenceTail(query.Search) is { } tail) bookings = bookings.Where(b => b.Id.ToString().EndsWith(tail));
            else return [];
        }
        return await bookings.OrderByDescending(b => b.CreatedAtUtc).Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Booking>> ListChangedAsync(Guid? providerId, BookingStatus status, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
        await db.Set<Booking>().AsNoTracking()
            .Where(b => b.Status == status && b.UpdatedAtUtc >= fromUtc && b.UpdatedAtUtc < toUtc && (providerId == null || b.ProviderId == providerId))
            .Take(ReportRowLimit).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Booking>> ListJobsAsync(Guid providerId, DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
        await db.Set<Booking>().AsNoTracking()
            .Where(b => b.ProviderId == providerId && b.StartUtc >= fromUtc && b.StartUtc < toUtc
                        && (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.InProgress || b.Status == BookingStatus.Completed))
            .OrderBy(b => b.StartUtc).Take(ReportRowLimit).ToListAsync(cancellationToken);

    public Task<int> CountBookedAsync(Guid providerId, DateTimeOffset sinceUtc, CancellationToken cancellationToken) =>
        db.Set<Booking>().CountAsync(b => b.ProviderId == providerId && b.CreatedAtUtc >= sinceUtc
            && b.Status != BookingStatus.PaymentPending && b.Status != BookingStatus.Expired, cancellationToken);

    public Task<int> CountByStatusAsync(BookingStatus status, CancellationToken cancellationToken) =>
        db.Set<Booking>().CountAsync(b => b.Status == status, cancellationToken);

    public async Task<Guid?> FindIdempotentResultAsync(Guid userId, string action, string key, CancellationToken cancellationToken) =>
        await db.Set<IdempotencyRecord>().Where(r => r.UserId == userId && r.Action == action && r.Key == key)
            .Select(r => (Guid?)r.ResourceId).FirstOrDefaultAsync(cancellationToken);

    public void Add(Hold hold) => db.Set<Hold>().Add(hold);
    public void Add(Booking booking) => db.Set<Booking>().Add(booking);
    public void Add(IdempotencyRecord record) => db.Set<IdempotencyRecord>().Add(record);

    public void SetOriginalRowVersion(Booking booking, byte[] rowVersion) =>
        db.Set<Booking>().Entry(booking).Property(b => b.RowVersion).OriginalValue = rowVersion;

    public async Task<IDbContextTransaction?> BeginTransactionAsync(CancellationToken cancellationToken) =>
        db.Database.CurrentTransaction is null ? await db.Database.BeginTransactionAsync(cancellationToken) : null;

    public Task SaveAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
