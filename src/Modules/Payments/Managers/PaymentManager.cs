using Marketplace.Modules.Payments.BusinessObjects;
using Marketplace.Modules.Payments.DataAccess;
using Marketplace.Modules.Payments.DataObjects;
using Marketplace.Modules.Payments.ExternalServices;
using Marketplace.SharedKernel.Auth;
using Marketplace.SharedKernel.Data;
using Marketplace.SharedKernel.Errors;
using Marketplace.SharedKernel.ModuleContracts;

namespace Marketplace.Modules.Payments.Managers;

/// <summary>Payments as the Bookings module uses them. Money only ever moves through the processor adapter.</summary>
public interface IPaymentManager
{
    /// <summary>
    /// Creates the payment for a booking and saves the current unit of work, so the booking
    /// and its payment are committed together.
    /// </summary>
    Task<PaymentInfo> CreateForBookingAsync(NewPayment input, CancellationToken cancellationToken);
    Task<PaymentInfo?> FindForBookingAsync(Guid bookingId, CancellationToken cancellationToken);
    Task<IReadOnlyDictionary<Guid, PaymentInfo>> GetForBookingsAsync(IReadOnlyCollection<Guid> bookingIds, CancellationToken cancellationToken);
    /// <summary>Where the consumer who made the booking pays for it. 404 for anyone else.</summary>
    Task<PaymentPage> GetPaymentPageAsync(Guid bookingId, CancellationToken cancellationToken);
    /// <summary>Returns everything paid for a booking and saves the unit of work. Returns the amount refunded (0 when nothing was paid).</summary>
    Task<long> RefundInFullAsync(Guid bookingId, CancellationToken cancellationToken);
    /// <summary>What the ledger says was charged and refunded in each calendar month (UTC) since a time. The caller decides who may know.</summary>
    Task<IReadOnlyList<LedgerMonth>> SumLedgerByMonthAsync(DateTimeOffset sinceUtc, CancellationToken cancellationToken);
}

public enum WebhookOutcome { Applied, Duplicate, Ignored }

public interface IPaymentWebhookHandler
{
    /// <summary>Verifies and applies a processor event exactly once. Throws 400 when the signature does not match.</summary>
    Task<WebhookOutcome> HandleAsync(string payload, string? signature, CancellationToken cancellationToken);
}

/// <summary>Lets a consumer play the processor's part while the sandbox adapter is in use.</summary>
public interface ISandboxPayments
{
    Task<WebhookOutcome> SimulateAsync(Guid bookingId, bool succeed, CancellationToken cancellationToken);
}

internal sealed class PaymentManager(
    IPaymentStore store, IPaymentProcessor processor, PaymentRefunds refunds, IPaymentOutcomeHandler outcomes, ICurrentActor actor, TimeProvider clock)
    : IPaymentManager, IPaymentWebhookHandler, ISandboxPayments
{
    public async Task<PaymentInfo> CreateForBookingAsync(NewPayment input, CancellationToken cancellationToken)
    {
        var intent = await processor.CreateIntentAsync(
            new ProcessorCharge(input.BookingId, input.Amount, input.Currency, input.Description, input.IdempotencyKey), cancellationToken);
        var now = clock.GetUtcNow();
        var payment = new Payment
        {
            Id = Guid.CreateVersion7(), BookingId = input.BookingId, ConsumerUserId = input.ConsumerUserId, ProviderId = input.ProviderId,
            Amount = input.Amount, Currency = input.Currency, Status = PaymentStatus.Pending,
            Processor = processor.Name, ProcessorIntentId = intent.IntentId, CreatedAtUtc = now, UpdatedAtUtc = now,
        };
        store.Add(payment);
        await store.SaveAsync(cancellationToken);
        return ToInfo(payment);
    }

    public async Task<PaymentInfo?> FindForBookingAsync(Guid bookingId, CancellationToken cancellationToken) =>
        await store.FindByBookingAsync(bookingId, tracked: false, cancellationToken) is { } payment ? ToInfo(payment) : null;

    public async Task<IReadOnlyDictionary<Guid, PaymentInfo>> GetForBookingsAsync(IReadOnlyCollection<Guid> bookingIds, CancellationToken cancellationToken) =>
        (await store.ListByBookingsAsync(bookingIds, cancellationToken)).ToDictionary(p => p.BookingId, ToInfo);

    public async Task<IReadOnlyList<LedgerMonth>> SumLedgerByMonthAsync(DateTimeOffset sinceUtc, CancellationToken cancellationToken) =>
        [.. (await store.ListLedgerSinceAsync(sinceUtc, cancellationToken))
            .GroupBy(e => new DateOnly(e.OccurredAtUtc.UtcDateTime.Year, e.OccurredAtUtc.UtcDateTime.Month, 1))
            .Select(month => new LedgerMonth(month.Key,
                month.Where(e => e.Type == LedgerEntryType.Charge).Sum(e => e.Amount),
                -month.Where(e => e.Type == LedgerEntryType.Refund).Sum(e => e.Amount)))];

    public async Task<PaymentPage> GetPaymentPageAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        var payment = await FindOwnAsync(bookingId, cancellationToken);
        // Once money has moved there is nothing left to pay, and a payment begun with another
        // processor means nothing to this one: in both cases the processor is not asked.
        var url = payment.Status is PaymentStatus.Pending or PaymentStatus.Failed && payment.Processor == processor.Name
            ? await processor.GetPaymentPageAsync(payment.ProcessorIntentId, cancellationToken)
            : null;
        return new PaymentPage(payment.Processor, url);
    }

    public async Task<long> RefundInFullAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        // Under the payment's lock, so a refund staff issue at the same moment cannot count on the same money.
        await using var transaction = await store.BeginTransactionAsync(cancellationToken);
        await store.LockPaymentAsync(bookingId, cancellationToken);
        var payment = await store.FindByBookingAsync(bookingId, tracked: true, cancellationToken);
        var refundable = payment is null ? 0 : RefundRules.Remaining(payment.Status, payment.Amount, payment.RefundedAmount);
        if (refundable > 0) await refunds.ApplyAsync(payment!, refundable, $"cancel:{bookingId}", cancellationToken);
        await store.SaveAsync(cancellationToken);
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return refundable;
    }

    public async Task<WebhookOutcome> HandleAsync(string payload, string? signature, CancellationToken cancellationToken)
    {
        var processorEvent = processor.ReadWebhook(payload, signature)
            ?? throw new MarketplaceException(400, PaymentErrorCodes.InvalidSignature, "The webhook signature is not valid.");

        await using var transaction = await store.BeginTransactionAsync(cancellationToken);
        if (await store.EventSeenAsync(processorEvent.Id, cancellationToken)) return WebhookOutcome.Duplicate;

        var payment = await store.FindByIntentAsync(processorEvent.IntentId, cancellationToken);
        store.Add(new PaymentEvent { EventId = processorEvent.Id, Type = processorEvent.Type, PaymentId = payment?.Id, ReceivedAtUtc = clock.GetUtcNow() });
        var applies = payment is not null && PaymentRules.Applies(payment.Status, processorEvent.Type);
        if (applies) await ApplyAsync(payment!, processorEvent, cancellationToken);

        // False: the same event was delivered twice at once and the other delivery won.
        if (!await store.TrySaveAsync(cancellationToken)) return WebhookOutcome.Duplicate;
        if (transaction is not null) await transaction.CommitAsync(cancellationToken);
        return applies ? WebhookOutcome.Applied : WebhookOutcome.Ignored;
    }

    public async Task<WebhookOutcome> SimulateAsync(Guid bookingId, bool succeed, CancellationToken cancellationToken)
    {
        if (processor is not SandboxPaymentProcessor sandbox) throw Errors.NotFound();
        var payment = await FindOwnAsync(bookingId, cancellationToken);
        var (payload, signature) = sandbox.BuildWebhook(payment.ProcessorIntentId,
            succeed ? ProcessorEventTypes.PaymentSucceeded : ProcessorEventTypes.PaymentFailed);
        // Delivered through the same handler a real webhook uses, signature check included.
        return await HandleAsync(payload, signature, cancellationToken);
    }

    private async Task<Payment> FindOwnAsync(Guid bookingId, CancellationToken cancellationToken)
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        var payment = await store.FindByBookingAsync(bookingId, tracked: false, cancellationToken);
        if (payment is null || (payment.ConsumerUserId != actor.UserId && !actor.CanWriteAllTenants)) throw Errors.NotFound("Payment not found.");
        return payment;
    }

    private async Task ApplyAsync(Payment payment, ProcessorEvent processorEvent, CancellationToken cancellationToken)
    {
        payment.UpdatedAtUtc = clock.GetUtcNow();
        if (processorEvent.Type == ProcessorEventTypes.PaymentFailed)
        {
            payment.Status = PaymentStatus.Failed;
            await outcomes.PaymentFailedAsync(payment.BookingId, cancellationToken);
            return;
        }

        payment.Status = PaymentStatus.Paid;
        store.Add(Entry(payment, LedgerEntryType.Charge, payment.Amount, processorEvent.Id));
        // The booking decides: confirmed, or (its time was given away) the money goes straight back.
        if (await outcomes.PaymentSucceededAsync(payment.BookingId, cancellationToken) == PaymentAcceptance.RefundRequired)
            await refunds.ApplyAsync(payment, payment.Amount, $"auto:{processorEvent.Id}", cancellationToken);
    }

    private LedgerEntry Entry(Payment payment, LedgerEntryType type, long amount, string reference) => PaymentRefunds.Entry(payment, type, amount, reference, clock.GetUtcNow());

    private static PaymentInfo ToInfo(Payment p) =>
        new(p.Id, p.BookingId, p.Status, p.Amount, p.RefundedAmount, p.Currency, p.Processor, p.ProcessorIntentId);
}

/// <summary>
/// Returns money on a payment: asks the processor, then records it on the payment and in the
/// ledger. The caller saves. The one place refunds are applied, whoever asked for them.
/// </summary>
internal sealed class PaymentRefunds(IPaymentStore store, IPaymentProcessor processor, TimeProvider clock)
{
    /// <returns>The processor's id of the refund.</returns>
    public async Task<string> ApplyAsync(Payment payment, long amount, string idempotencyKey, CancellationToken cancellationToken)
    {
        var refund = await processor.RefundAsync(payment.ProcessorIntentId, amount, idempotencyKey, cancellationToken);
        var now = clock.GetUtcNow();
        payment.RefundedAmount += amount;
        payment.Status = payment.RefundedAmount >= payment.Amount ? PaymentStatus.Refunded : PaymentStatus.PartiallyRefunded;
        payment.UpdatedAtUtc = now;
        store.Add(Entry(payment, LedgerEntryType.Refund, -amount, refund.RefundId, now));
        return refund.RefundId;
    }

    public static LedgerEntry Entry(Payment payment, LedgerEntryType type, long amount, string reference, DateTimeOffset now) => new()
    {
        Id = Guid.CreateVersion7(), PaymentId = payment.Id, BookingId = payment.BookingId, Type = type, Amount = amount,
        Currency = payment.Currency, ProcessorReference = reference, OccurredAtUtc = now,
    };
}

/// <summary>Payout onboarding: whether the processor can pay a provider.</summary>
public interface IPayoutManager
{
    Task<PayoutAccountInfo> GetAsync(Guid providerId, CancellationToken cancellationToken);
    /// <summary>Starts (or repeats) the processor's hosted onboarding. Owners only.</summary>
    Task<PayoutAccountInfo> StartOnboardingAsync(Guid providerId, CancellationToken cancellationToken);
    /// <summary>True when services of this provider may take paid bookings.</summary>
    Task<bool> IsReadyAsync(Guid providerId, CancellationToken cancellationToken);
}

internal sealed class PayoutManager(IPaymentStore store, IPaymentProcessor processor, ICurrentActor actor, IAuditLog audit, TimeProvider clock) : IPayoutManager
{
    public async Task<PayoutAccountInfo> GetAsync(Guid providerId, CancellationToken cancellationToken)
    {
        Require(providerId, ProviderRole.Staff, forWrite: false);
        var account = await store.FindPayoutAccountAsync(providerId, cancellationToken);
        // An account opened with another processor (the sandbox, before a real one) is of no use to this one.
        if (account is null || account.Processor != processor.Name) return new PayoutAccountInfo(providerId, PayoutStatus.NotStarted, processor.Name);
        // The processor's onboarding form finishes on its side: while waiting, ask it where the account stands.
        if (account.Status == PayoutStatus.Pending)
        {
            var status = await processor.GetPayoutStatusAsync(account.ProcessorAccountId, cancellationToken);
            if (status != account.Status)
            {
                (account.Status, account.UpdatedAtUtc) = (status, clock.GetUtcNow());
                audit.Record("provider.payout_status", "Provider", providerId.ToString(), data: new { status = status.ToString() });
                await store.SaveAsync(cancellationToken);
            }
        }
        return new PayoutAccountInfo(providerId, account.Status, account.Processor);
    }

    public async Task<PayoutAccountInfo> StartOnboardingAsync(Guid providerId, CancellationToken cancellationToken)
    {
        Require(providerId, ProviderRole.Owner, forWrite: true);
        var account = await store.FindPayoutAccountAsync(providerId, cancellationToken);
        // An account opened with another processor (the sandbox) means nothing to this one.
        var existing = account?.Processor == processor.Name ? account.ProcessorAccountId : null;
        var onboarded = await processor.OnboardPayoutAccountAsync(providerId, existing, cancellationToken);
        if (account is null) store.Add(account = new PayoutAccount { ProviderId = providerId });
        (account.Processor, account.ProcessorAccountId, account.Status, account.UpdatedAtUtc) =
            (processor.Name, onboarded.AccountId, onboarded.Status, clock.GetUtcNow());
        audit.Record("provider.payout_onboarding", "Provider", providerId.ToString(), data: new { status = onboarded.Status.ToString() });
        await store.SaveAsync(cancellationToken);
        return new PayoutAccountInfo(providerId, onboarded.Status, processor.Name, onboarded.OnboardingUrl);
    }

    public Task<bool> IsReadyAsync(Guid providerId, CancellationToken cancellationToken) => store.PayoutReadyAsync(providerId, processor.Name, cancellationToken);

    private void Require(Guid providerId, ProviderRole minimum, bool forWrite)
    {
        if (!actor.IsAuthenticated) throw Errors.Unauthenticated();
        if (!actor.HasProviderRole(providerId, minimum) && !(forWrite ? actor.CanWriteAllTenants : actor.CanReadAllTenants)) throw Errors.Forbidden();
    }
}
