using Marketplace.Modules.Payments.BusinessObjects;
using Marketplace.Modules.Payments.DataObjects;
using Marketplace.SharedKernel.Data;
using Microsoft.EntityFrameworkCore;

namespace Marketplace.Modules.Payments.DataAccess;

/// <summary>Persistence for staff-issued refunds and reconciliation.</summary>
public interface IPaymentOperationsStore
{
    Task<Payment?> FindPaymentAsync(Guid paymentId, CancellationToken cancellationToken);
    Task<RefundRequest?> FindRefundAsync(Guid id, CancellationToken cancellationToken);
    Task<IReadOnlyList<RefundRequest>> ListRefundsAsync(RefundRequestStatus? status, Guid? bookingId, int limit, CancellationToken cancellationToken);
    /// <summary>What is waiting for a second admin on this payment.</summary>
    Task<long> SumPendingRefundsAsync(Guid paymentId, CancellationToken cancellationToken);
    void Add(RefundRequest request);
    /// <summary>Reads a refund request again from the database, replacing what this unit of work holds.</summary>
    Task ReloadAsync(RefundRequest request, CancellationToken cancellationToken);

    /// <summary>Payments changed since the given time, plus the given ones, newest first.</summary>
    Task<IReadOnlyList<Payment>> ListForReconciliationAsync(DateTimeOffset changedSinceUtc, IReadOnlyCollection<Guid> alsoPaymentIds, int limit, CancellationToken cancellationToken);
    /// <summary>Per payment, what its ledger lines add up to: charges and (as a positive amount) refunds.</summary>
    Task<IReadOnlyDictionary<Guid, (long Charged, long Refunded)>> SumLedgerAsync(IReadOnlyCollection<Guid> paymentIds, CancellationToken cancellationToken);
    Task<ReconciliationRun?> FindLatestRunAsync(CancellationToken cancellationToken);
    Task<IReadOnlyList<ReconciliationRun>> ListRunsAsync(int limit, CancellationToken cancellationToken);
    Task<IReadOnlyList<ReconciliationFinding>> ListFindingsAsync(Guid runId, CancellationToken cancellationToken);
    void Add(ReconciliationRun run);
    void Add(ReconciliationFinding finding);
    Task SaveAsync(CancellationToken cancellationToken);
}

internal sealed class PaymentOperationsStore(IMarketplaceDb db) : IPaymentOperationsStore
{
    public Task<Payment?> FindPaymentAsync(Guid paymentId, CancellationToken cancellationToken) =>
        db.Set<Payment>().FirstOrDefaultAsync(p => p.Id == paymentId, cancellationToken);

    public Task<RefundRequest?> FindRefundAsync(Guid id, CancellationToken cancellationToken) =>
        db.Set<RefundRequest>().FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public async Task<IReadOnlyList<RefundRequest>> ListRefundsAsync(RefundRequestStatus? status, Guid? bookingId, int limit, CancellationToken cancellationToken)
    {
        var requests = db.Set<RefundRequest>().AsNoTracking();
        if (status is { } wanted) requests = requests.Where(r => r.Status == wanted);
        if (bookingId is { } booking) requests = requests.Where(r => r.BookingId == booking);
        return await requests.OrderByDescending(r => r.RequestedAtUtc).Take(limit).ToListAsync(cancellationToken);
    }

    public async Task<long> SumPendingRefundsAsync(Guid paymentId, CancellationToken cancellationToken) =>
        await db.Set<RefundRequest>().Where(r => r.PaymentId == paymentId && r.Status == RefundRequestStatus.PendingApproval)
            .SumAsync(r => (long?)r.Amount, cancellationToken) ?? 0;

    public void Add(RefundRequest request) => db.Set<RefundRequest>().Add(request);

    public Task ReloadAsync(RefundRequest request, CancellationToken cancellationToken) =>
        db.Set<RefundRequest>().Entry(request).ReloadAsync(cancellationToken);

    public async Task<IReadOnlyList<Payment>> ListForReconciliationAsync(DateTimeOffset changedSinceUtc, IReadOnlyCollection<Guid> alsoPaymentIds, int limit, CancellationToken cancellationToken) =>
        await db.Set<Payment>().AsNoTracking().Where(p => p.UpdatedAtUtc >= changedSinceUtc || alsoPaymentIds.Contains(p.Id))
            .OrderByDescending(p => p.UpdatedAtUtc).Take(limit).ToListAsync(cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, (long Charged, long Refunded)>> SumLedgerAsync(IReadOnlyCollection<Guid> paymentIds, CancellationToken cancellationToken)
    {
        if (paymentIds.Count == 0) return new Dictionary<Guid, (long, long)>();
        var sums = await db.Set<LedgerEntry>().AsNoTracking().Where(e => paymentIds.Contains(e.PaymentId))
            .GroupBy(e => new { e.PaymentId, e.Type }).Select(g => new { g.Key.PaymentId, g.Key.Type, Total = g.Sum(e => e.Amount) })
            .ToListAsync(cancellationToken);
        return sums.GroupBy(s => s.PaymentId).ToDictionary(g => g.Key, g => (
            g.Where(s => s.Type == LedgerEntryType.Charge).Sum(s => s.Total),
            -g.Where(s => s.Type == LedgerEntryType.Refund).Sum(s => s.Total)));
    }

    public Task<ReconciliationRun?> FindLatestRunAsync(CancellationToken cancellationToken) =>
        db.Set<ReconciliationRun>().AsNoTracking().OrderByDescending(r => r.StartedAtUtc).FirstOrDefaultAsync(cancellationToken);

    public async Task<IReadOnlyList<ReconciliationRun>> ListRunsAsync(int limit, CancellationToken cancellationToken) =>
        await db.Set<ReconciliationRun>().AsNoTracking().OrderByDescending(r => r.StartedAtUtc).Take(limit).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<ReconciliationFinding>> ListFindingsAsync(Guid runId, CancellationToken cancellationToken) =>
        await db.Set<ReconciliationFinding>().AsNoTracking().Where(f => f.RunId == runId).OrderBy(f => f.BookingId).ThenBy(f => f.Kind).ToListAsync(cancellationToken);

    public void Add(ReconciliationRun run) => db.Set<ReconciliationRun>().Add(run);

    public void Add(ReconciliationFinding finding) => db.Set<ReconciliationFinding>().Add(finding);

    public Task SaveAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
