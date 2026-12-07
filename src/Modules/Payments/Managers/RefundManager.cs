using Marketplace.Modules.Payments.BusinessObjects;
using Marketplace.Modules.Payments.Configuration;
using Marketplace.Modules.Payments.DataAccess;
using Marketplace.Modules.Payments.DataObjects;
using Marketplace.Modules.Payments.ExternalServices;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.ModuleContracts;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Marketplace.Modules.Payments.Managers;

/// <summary>
/// Refunds platform staff issue outside the cancellation policy (ADR 0012). Every refund has
/// an amount and a reason and is recorded with who asked. At or above the configured amount
/// a second admin has to approve before any money moves.
/// </summary>
public interface IRefundManager
{
    /// <summary>The payment, ledger lines and refunds of one booking. Admin and support.</summary>
    Task<PaymentDetails> GetPaymentDetailsAsync(Guid bookingId, CancellationToken cancellationToken);
    /// <summary>Issues a refund, or (for a large one) asks another admin to approve it. Admin only.</summary>
    Task<RefundRequestInfo> RequestAsync(Guid bookingId, long amount, string? reason, Guid? caseId, CancellationToken cancellationToken);
    /// <summary>Approves a waiting refund and returns the money. An admin other than the one who asked.</summary>
    Task<RefundRequestInfo> ApproveAsync(Guid refundId, CancellationToken cancellationToken);
    /// <summary>Turns a waiting refund down. Any admin, including the one who asked.</summary>
    Task<RefundRequestInfo> RejectAsync(Guid refundId, string? reason, CancellationToken cancellationToken);
    Task<IReadOnlyList<RefundRequestInfo>> ListAsync(RefundRequestStatus? status, int? limit, CancellationToken cancellationToken);
}

public static class PaymentEvents
{
    /// <summary>Staff returned money on a booking outside a cancellation.</summary>
    public const string Refunded = "payment.refunded";
}

internal sealed class RefundManager(
    IPaymentStore payments, IPaymentOperationsStore store, PaymentRefunds refunds, IPaymentProcessor processor,
    IBookingDirectory bookings, IUserDirectory users, ICurrentActor actor, IAuditLog audit, IOutbox outbox,
    IOptions<PaymentsOptions> options, TimeProvider clock) : IRefundManager
{
    private long Threshold => options.Value.RefundApprovalThreshold;

    public async Task<PaymentDetails> GetPaymentDetailsAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        RequireStaff();
        var payment = await payments.FindByBookingAsync(bookingId, tracked: false, cancellationToken) ?? throw Errors.NotFound("Payment not found.");
        var ledger = await payments.ListLedgerAsync(bookingId, cancellationToken);
        var requests = await store.ListRefundsAsync(null, bookingId, 100, cancellationToken);
        var waiting = requests.Where(r => r.Status == RefundRequestStatus.PendingApproval).Sum(r => r.Amount);
        return new PaymentDetails(
            new PaymentInfo(payment.Id, payment.BookingId, payment.Status, payment.Amount, payment.RefundedAmount, payment.Currency, payment.Processor, payment.ProcessorIntentId),
            Math.Max(0, RefundRules.Remaining(payment.Status, payment.Amount, payment.RefundedAmount) - waiting), Threshold,
            [.. ledger.Select(e => new LedgerLine(e.Id, e.Type, e.Amount, e.Currency, e.ProcessorReference, e.OccurredAtUtc))],
            await ToInfosAsync(requests, cancellationToken));
    }

    public async Task<RefundRequestInfo> RequestAsync(Guid bookingId, long amount, string? reason, Guid? caseId, CancellationToken cancellationToken)
    {
        var adminId = RequireAdmin();
        var errors = new ValidationErrors().Required("reason", reason, RefundRules.MaxReasonLength);
        if (amount <= 0) errors.Add("amount", "Enter an amount above zero.");
        errors.ThrowIfAny();

        await using var transaction = await payments.BeginTransactionAsync(cancellationToken);
        await payments.LockPaymentAsync(bookingId, cancellationToken);
        var payment = await payments.FindByBookingAsync(bookingId, tracked: true, cancellationToken) ?? throw Errors.NotFound("Payment not found.");
        var left = Refundable(payment) - await store.SumPendingRefundsAsync(payment.Id, cancellationToken);
        if (left <= 0) throw NothingLeft(payment);
        if (amount > left)
            throw Errors.Invalid("amount", $"At most {ReconciliationRules.Money(left, payment.Currency)} can still be refunded on this booking.");

        var now = clock.GetUtcNow();
        var request = new RefundRequest
        {
            Id = Guid.CreateVersion7(), PaymentId = payment.Id, BookingId = bookingId, Amount = amount, Currency = payment.Currency,
            Reason = reason!.Trim(), CaseId = caseId, Status = RefundRequestStatus.PendingApproval, RequestedByUserId = adminId, RequestedAtUtc = now,
        };
        store.Add(request);
        if (RefundRules.NeedsSecondApproval(amount, Threshold))
            audit.Record("refund.requested", "Booking", bookingId.ToString(), request.Reason, new { refundId = request.Id, amount, request.Currency, caseId });
        else
            await IssueAsync(request, payment, approvedBy: null, cancellationToken);
        await store.SaveAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await ToInfosAsync([request], cancellationToken))[0];
    }

    public async Task<RefundRequestInfo> ApproveAsync(Guid refundId, CancellationToken cancellationToken)
    {
        var adminId = RequireAdmin();
        var found = await store.FindRefundAsync(refundId, cancellationToken) ?? throw Errors.NotFound("Refund not found.");

        await using var transaction = await payments.BeginTransactionAsync(cancellationToken);
        await payments.LockPaymentAsync(found.BookingId, cancellationToken);
        // Read again under the lock: another admin may have decided meanwhile.
        var request = await ReloadAsync(found, cancellationToken);
        if (request.Status != RefundRequestStatus.PendingApproval) throw AlreadyDecided(request);
        if (request.RequestedByUserId == adminId)
            throw Errors.Conflict("A refund of this size needs a second admin. Ask another admin to approve it.", PaymentErrorCodes.RefundNeedsAnotherAdmin);

        var payment = await store.FindPaymentAsync(request.PaymentId, cancellationToken) ?? throw Errors.NotFound("Payment not found.");
        var left = Refundable(payment);
        if (request.Amount > left)
            throw Errors.Conflict(left > 0
                ? $"Only {ReconciliationRules.Money(left, payment.Currency)} is left to refund on this booking. Reject this request and ask for a smaller amount."
                : "Nothing is left to refund on this booking. Reject this request.", PaymentErrorCodes.NotRefundable);

        await IssueAsync(request, payment, approvedBy: adminId, cancellationToken);
        await store.SaveAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return (await ToInfosAsync([request], cancellationToken))[0];
    }

    public async Task<RefundRequestInfo> RejectAsync(Guid refundId, string? reason, CancellationToken cancellationToken)
    {
        var adminId = RequireAdmin();
        new ValidationErrors().Required("reason", reason, RefundRules.MaxReasonLength).ThrowIfAny();
        var request = await store.FindRefundAsync(refundId, cancellationToken) ?? throw Errors.NotFound("Refund not found.");
        if (request.Status != RefundRequestStatus.PendingApproval) throw AlreadyDecided(request);

        (request.Status, request.DecidedByUserId, request.DecidedAtUtc, request.DecisionReason) =
            (RefundRequestStatus.Rejected, adminId, clock.GetUtcNow(), reason!.Trim());
        audit.Record("refund.rejected", "Booking", request.BookingId.ToString(), request.DecisionReason, new { refundId = request.Id, request.Amount, request.Currency });
        try
        {
            await store.SaveAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw Errors.Stale();
        }
        return (await ToInfosAsync([request], cancellationToken))[0];
    }

    public async Task<IReadOnlyList<RefundRequestInfo>> ListAsync(RefundRequestStatus? status, int? limit, CancellationToken cancellationToken)
    {
        RequireStaff();
        if (status is { } wanted && !Enum.IsDefined(wanted)) throw Errors.Invalid("status", "Unknown status.");
        return await ToInfosAsync(await store.ListRefundsAsync(status, null, Math.Clamp(limit ?? 50, 1, 200), cancellationToken), cancellationToken);
    }

    /// <summary>Returns the money and records it. The caller holds the payment's lock and saves.</summary>
    private async Task IssueAsync(RefundRequest request, Payment payment, Guid? approvedBy, CancellationToken cancellationToken)
    {
        // The request's own id is the key, so a repeated attempt can never return the money twice.
        request.ProcessorRefundId = await refunds.ApplyAsync(payment, request.Amount, $"refund:{request.Id:N}", cancellationToken);
        request.Status = RefundRequestStatus.Completed;
        if (approvedBy is not null) (request.DecidedByUserId, request.DecidedAtUtc) = (approvedBy, clock.GetUtcNow());
        audit.Record("refund.issued", "Booking", request.BookingId.ToString(), request.Reason, new
        {
            refundId = request.Id, request.Amount, request.Currency, request.CaseId, requestedBy = request.RequestedByUserId, approvedBy,
        });
        var booking = await bookings.FindAsync(request.BookingId, cancellationToken);
        outbox.Enqueue(PaymentEvents.Refunded, new
        {
            bookingId = request.BookingId, consumerUserId = payment.ConsumerUserId, providerId = payment.ProviderId, amount = request.Amount,
            currency = request.Currency, reference = booking?.Reference, serviceName = booking?.ServiceName, providerName = booking?.ProviderName,
        });
    }

    /// <summary>What can be returned on a payment by this host's processor.</summary>
    private long Refundable(Payment payment)
    {
        if (payment.Processor != processor.Name)
            throw Errors.Conflict($"This payment was taken through {payment.Processor}, which this site is not using now, so it cannot be refunded from here.", PaymentErrorCodes.NotRefundable);
        return RefundRules.Remaining(payment.Status, payment.Amount, payment.RefundedAmount);
    }

    private async Task<RefundRequest> ReloadAsync(RefundRequest request, CancellationToken cancellationToken)
    {
        await store.ReloadAsync(request, cancellationToken);
        return request;
    }

    private static MarketplaceException NothingLeft(Payment payment) => Errors.Conflict(
        payment.Status is PaymentStatus.Pending or PaymentStatus.Failed
            ? "Nothing was paid for this booking, so there is nothing to refund."
            : "Everything paid for this booking has been refunded or is waiting for approval.", PaymentErrorCodes.NotRefundable);

    private static MarketplaceException AlreadyDecided(RefundRequest request) =>
        Errors.Conflict(request.Status == RefundRequestStatus.Completed ? "This refund was already issued." : "This refund was already rejected.");

    private async Task<IReadOnlyList<RefundRequestInfo>> ToInfosAsync(IReadOnlyList<RefundRequest> requests, CancellationToken cancellationToken)
    {
        var people = await users.GetAsync(
            [.. requests.SelectMany(r => new[] { r.RequestedByUserId, r.DecidedByUserId ?? r.RequestedByUserId }).Distinct()], cancellationToken);
        var booked = await bookings.GetAsync([.. requests.Select(r => r.BookingId).Distinct()], cancellationToken);
        string Name(Guid id) => people.GetValueOrDefault(id)?.DisplayName ?? "";
        return [.. requests.Select(r => new RefundRequestInfo(
            r.Id, r.BookingId, booked.GetValueOrDefault(r.BookingId)?.Reference ?? "", r.Amount, r.Currency, r.Reason, r.CaseId, r.Status,
            r.RequestedByUserId, Name(r.RequestedByUserId), r.RequestedAtUtc,
            r.DecidedByUserId, r.DecidedByUserId is { } decider ? Name(decider) : null, r.DecidedAtUtc, r.DecisionReason))];
    }

    private void RequireStaff()
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        if (actor.PlatformRole is not (PlatformRole.Admin or PlatformRole.Support)) throw Errors.Forbidden();
    }

    private Guid RequireAdmin()
    {
        var userId = actor.UserId ?? throw Errors.Unauthenticated();
        return actor.PlatformRole == PlatformRole.Admin ? userId : throw Errors.Forbidden();
    }
}
