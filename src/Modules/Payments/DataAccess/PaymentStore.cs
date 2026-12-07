using Marketplace.Modules.Payments.BusinessObjects;
using Marketplace.Modules.Payments.DataObjects;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace Marketplace.Modules.Payments.DataAccess;

public interface IPaymentStore
{
    Task<Payment?> FindByBookingAsync(Guid bookingId, bool tracked, CancellationToken cancellationToken);
    Task<Payment?> FindByIntentAsync(string intentId, CancellationToken cancellationToken);
    Task<IReadOnlyList<Payment>> ListByBookingsAsync(IReadOnlyCollection<Guid> bookingIds, CancellationToken cancellationToken);
    Task<bool> EventSeenAsync(string eventId, CancellationToken cancellationToken);
    Task<IReadOnlyList<LedgerEntry>> ListLedgerAsync(Guid bookingId, CancellationToken cancellationToken);
    /// <summary>Ledger lines since a time, as (when, type, amount, currency).</summary>
    Task<IReadOnlyList<LedgerEntry>> ListLedgerSinceAsync(DateTimeOffset sinceUtc, CancellationToken cancellationToken);
    Task<PayoutAccount?> FindPayoutAccountAsync(Guid providerId, CancellationToken cancellationToken);
    /// <summary>Whether the named processor can pay this provider. An account with another processor does not count.</summary>
    Task<bool> PayoutReadyAsync(Guid providerId, string processor, CancellationToken cancellationToken);
    void Add(Payment payment);
    void Add(PaymentEvent paymentEvent);
    void Add(LedgerEntry entry);
    void Add(PayoutAccount account);
    /// <summary>
    /// Serializes everything that returns money on one booking's payment, so two refunds can
    /// never both count on the same remaining amount. Held until the current transaction ends.
    /// </summary>
    Task LockPaymentAsync(Guid bookingId, CancellationToken cancellationToken);
    /// <summary>Uses the unit of work's open transaction, or starts one.</summary>
    Task<IDbContextTransaction?> BeginTransactionAsync(CancellationToken cancellationToken);
    /// <summary>Saves; false when another unit of work already recorded the same event or changed the same payment.</summary>
    Task<bool> TrySaveAsync(CancellationToken cancellationToken);
    Task SaveAsync(CancellationToken cancellationToken);
}

internal sealed class PaymentStore(IMarketplaceDb db) : IPaymentStore
{
    public Task<Payment?> FindByBookingAsync(Guid bookingId, bool tracked, CancellationToken cancellationToken)
    {
        var query = db.Set<Payment>().Where(p => p.BookingId == bookingId);
        return (tracked ? query : query.AsNoTracking()).FirstOrDefaultAsync(cancellationToken);
    }

    public Task<Payment?> FindByIntentAsync(string intentId, CancellationToken cancellationToken) =>
        db.Set<Payment>().FirstOrDefaultAsync(p => p.ProcessorIntentId == intentId, cancellationToken);

    public async Task<IReadOnlyList<Payment>> ListByBookingsAsync(IReadOnlyCollection<Guid> bookingIds, CancellationToken cancellationToken) =>
        bookingIds.Count == 0 ? [] : await db.Set<Payment>().AsNoTracking().Where(p => bookingIds.Contains(p.BookingId)).ToListAsync(cancellationToken);

    public Task<bool> EventSeenAsync(string eventId, CancellationToken cancellationToken) =>
        db.Set<PaymentEvent>().AnyAsync(e => e.EventId == eventId, cancellationToken);

    public async Task<IReadOnlyList<LedgerEntry>> ListLedgerAsync(Guid bookingId, CancellationToken cancellationToken) =>
        await db.Set<LedgerEntry>().AsNoTracking().Where(e => e.BookingId == bookingId).OrderBy(e => e.OccurredAtUtc).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<LedgerEntry>> ListLedgerSinceAsync(DateTimeOffset sinceUtc, CancellationToken cancellationToken) =>
        await db.Set<LedgerEntry>().AsNoTracking().Where(e => e.OccurredAtUtc >= sinceUtc).ToListAsync(cancellationToken);

    public Task<PayoutAccount?> FindPayoutAccountAsync(Guid providerId, CancellationToken cancellationToken) =>
        db.Set<PayoutAccount>().FirstOrDefaultAsync(a => a.ProviderId == providerId, cancellationToken);

    public Task<bool> PayoutReadyAsync(Guid providerId, string processor, CancellationToken cancellationToken) =>
        // Trusted yes/no for checkout: only whether paid bookings are possible crosses the tenant boundary.
        db.Set<PayoutAccount>().IgnoreQueryFilters().AnyAsync(a => a.ProviderId == providerId && a.Processor == processor && a.Status == PayoutStatus.Ready, cancellationToken);

    public void Add(Payment payment) => db.Set<Payment>().Add(payment);

    public void Add(PaymentEvent paymentEvent) => db.Set<PaymentEvent>().Add(paymentEvent);

    public void Add(LedgerEntry entry) => db.Set<LedgerEntry>().Add(entry);

    public void Add(PayoutAccount account) => db.Set<PayoutAccount>().Add(account);

    public async Task LockPaymentAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        if (db.Database.CurrentTransaction is null) throw new InvalidOperationException("Lock the payment inside a transaction.");
        var resource = $"payment:{bookingId:N}";
        await db.Database.ExecuteSqlInterpolatedAsync($"""
            DECLARE @result int;
            EXEC @result = sp_getapplock @Resource = {resource}, @LockMode = 'Exclusive', @LockOwner = 'Transaction', @LockTimeout = 15000;
            IF @result < 0 THROW 51000, 'Could not lock the payment.', 1;
            """, cancellationToken);
    }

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
}
