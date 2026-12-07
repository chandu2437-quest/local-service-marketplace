namespace Marketplace.Modules.Payments.BusinessObjects;

/// <summary>Where the money for one booking stands. Separate from the booking's own lifecycle.</summary>
public enum PaymentStatus
{
    Pending = 0,
    Paid = 1,
    Failed = 2,
    Refunded = 3,
    PartiallyRefunded = 4,
}

public enum PayoutStatus
{
    NotStarted = 0,
    Pending = 1,
    /// <summary>The processor can pay this provider, so its services can take paid bookings.</summary>
    Ready = 2,
}

public enum LedgerEntryType
{
    Charge = 0,
    Refund = 1,
}

/// <summary>A booking's payment as other modules and the API see it. Amounts are integer minor units.</summary>
public sealed record PaymentInfo(
    Guid Id, Guid BookingId, PaymentStatus Status, long Amount, long RefundedAmount, string Currency, string Processor, string ProcessorIntentId);

/// <param name="Description">What the consumer is paying for, as shown on the processor's payment page.</param>
public sealed record NewPayment(Guid BookingId, Guid ConsumerUserId, Guid ProviderId, long Amount, string Currency, string Description, string IdempotencyKey);

/// <param name="OnboardingUrl">The processor's hosted form the owner still has to complete; only set when onboarding was just started.</param>
public sealed record PayoutAccountInfo(Guid ProviderId, PayoutStatus Status, string Processor, Uri? OnboardingUrl = null);

/// <param name="Url">The processor's hosted payment page; null when the web app's sandbox page stands in for it.</param>
public sealed record PaymentPage(string Processor, Uri? Url);

/// <summary>What a processor webhook says, after its signature was verified.</summary>
public sealed record ProcessorEvent(string Id, string Type, string IntentId);

public static class ProcessorEventTypes
{
    public const string PaymentSucceeded = "payment_intent.succeeded";
    public const string PaymentFailed = "payment_intent.payment_failed";
}

/// <summary>Ledger totals of one calendar month (UTC). Refunds as a positive amount.</summary>
public sealed record LedgerMonth(DateOnly Month, long Charged, long Refunded);

public static class PaymentErrorCodes
{
    public const string InvalidSignature = "payment.invalid_signature";
    public const string ProcessorUnavailable = "payment.processor_unavailable";
    public const string NotRefundable = "payment.not_refundable";
    public const string RefundNeedsAnotherAdmin = "payment.refund_needs_another_admin";
}

public static class PaymentRules
{
    /// <summary>
    /// Whether an event may still change a payment. Events can arrive twice or out of order:
    /// once money has been taken or returned, a late "failed" must not undo it.
    /// </summary>
    public static bool Applies(PaymentStatus current, string eventType) => eventType switch
    {
        ProcessorEventTypes.PaymentSucceeded => current is PaymentStatus.Pending or PaymentStatus.Failed,
        ProcessorEventTypes.PaymentFailed => current is PaymentStatus.Pending,
        _ => false,
    };
}
