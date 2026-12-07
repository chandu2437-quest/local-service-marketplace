using System.Globalization;
using Marketplace.SharedKernel.ModuleContracts;

namespace Marketplace.Modules.Payments.BusinessObjects;

public enum RefundRequestStatus
{
    /// <summary>Large enough to need a second admin, who has not decided yet.</summary>
    PendingApproval = 0,
    /// <summary>The money was returned through the processor.</summary>
    Completed = 1,
    Rejected = 2,
}

/// <summary>A refund an admin asked for, outside the cancellation policy.</summary>
public sealed record RefundRequestInfo(
    Guid Id, Guid BookingId, string BookingReference, long Amount, string Currency, string Reason, Guid? CaseId, RefundRequestStatus Status,
    Guid RequestedByUserId, string RequestedByName, DateTimeOffset RequestedAtUtc,
    Guid? DecidedByUserId, string? DecidedByName, DateTimeOffset? DecidedAtUtc, string? DecisionReason);

public sealed record LedgerLine(Guid Id, LedgerEntryType Type, long Amount, string Currency, string ProcessorReference, DateTimeOffset OccurredAtUtc);

/// <summary>Everything about the money of one booking, for platform staff.</summary>
/// <param name="Refundable">What is left to return, less what is already waiting for approval.</param>
public sealed record PaymentDetails(
    PaymentInfo Payment, long Refundable, long ApprovalThreshold, IReadOnlyList<LedgerLine> Ledger, IReadOnlyList<RefundRequestInfo> Refunds);

/// <summary>What the processor says about a payment, for reconciliation.</summary>
public sealed record ProcessorChargeState(bool Paid, long AmountPaid, long AmountRefunded, bool Disputed);

public enum ReconciliationFindingKind
{
    /// <summary>The ledger's charges do not add up to what the payment says was paid.</summary>
    LedgerCharge = 0,
    /// <summary>The ledger's refunds do not add up to what the payment says was returned.</summary>
    LedgerRefund = 1,
    /// <summary>The payment's status contradicts its own amounts.</summary>
    Status = 2,
    BookingMissing = 3,
    /// <summary>The booking went ahead although nothing was charged.</summary>
    BookingWithoutPayment = 4,
    /// <summary>Money is kept for a booking that never took place.</summary>
    PaymentWithoutBooking = 5,
    /// <summary>The processor took the money but the marketplace never heard: a missed webhook.</summary>
    MissedPayment = 6,
    ProcessorUnpaid = 7,
    ProcessorAmount = 8,
    /// <summary>The processor returned a different amount, for example a refund made on its dashboard.</summary>
    ProcessorRefund = 9,
    ProcessorDispute = 10,
}

/// <summary>A payment with what its ledger lines add up to. Refunds are given as a positive amount.</summary>
public sealed record PaymentFacts(Guid PaymentId, Guid BookingId, PaymentStatus Status, long Amount, long RefundedAmount, string Currency, long LedgerCharged, long LedgerRefunded);

public sealed record Finding(ReconciliationFindingKind Kind, string Detail);

public sealed record ReconciliationFindingInfo(Guid Id, Guid PaymentId, Guid BookingId, string BookingReference, ReconciliationFindingKind Kind, string Detail);

public sealed record ReconciliationRunInfo(
    Guid Id, DateTimeOffset StartedAtUtc, DateTimeOffset FinishedAtUtc, string Trigger, int PaymentsChecked, int ProcessorChecked,
    bool ProcessorUnavailable, bool Truncated, int FindingCount, long ChargedTotal, long RefundedTotal, string Currency);

/// <param name="Latest">Null until reconciliation has run once.</param>
public sealed record ReconciliationOverview(ReconciliationRunInfo? Latest, IReadOnlyList<ReconciliationFindingInfo> Findings, IReadOnlyList<ReconciliationRunInfo> RecentRuns);

public static class RefundRules
{
    public const int MaxReasonLength = 500;

    /// <summary>What can still be returned on a payment. Nothing before it is paid.</summary>
    public static long Remaining(PaymentStatus status, long amount, long refundedAmount) =>
        status is PaymentStatus.Paid or PaymentStatus.PartiallyRefunded ? Math.Max(0, amount - refundedAmount) : 0;

    /// <summary>Whether a refund of this size needs a second admin. A threshold of zero means every refund does.</summary>
    public static bool NeedsSecondApproval(long amount, long threshold) => amount >= threshold;
}

/// <summary>
/// The checks reconciliation makes for one payment: the payment against its ledger lines,
/// against its booking and, when the processor can be asked, against the processor.
/// </summary>
public static class ReconciliationRules
{
    private static readonly CultureInfo English = CultureInfo.GetCultureInfo("en-US");

    public static string Money(long minorUnits, string currency) => $"{(minorUnits / 100m).ToString("N2", English)} {currency}";

    public static IReadOnlyList<Finding> Check(PaymentFacts p, BookingPhase? booking, ProcessorChargeState? processor)
    {
        var findings = new List<Finding>();
        string M(long amount) => Money(amount, p.Currency);
        var charged = p.Status is PaymentStatus.Paid or PaymentStatus.PartiallyRefunded or PaymentStatus.Refunded;

        var expectedCharge = charged ? p.Amount : 0;
        if (p.LedgerCharged != expectedCharge)
            findings.Add(new(ReconciliationFindingKind.LedgerCharge, $"The ledger shows {M(p.LedgerCharged)} charged; the payment says {M(expectedCharge)}."));
        if (p.LedgerRefunded != p.RefundedAmount)
            findings.Add(new(ReconciliationFindingKind.LedgerRefund, $"The ledger shows {M(p.LedgerRefunded)} refunded; the payment says {M(p.RefundedAmount)}."));

        var consistent = p.Status switch
        {
            PaymentStatus.Refunded => p.RefundedAmount == p.Amount,
            PaymentStatus.PartiallyRefunded => p.RefundedAmount > 0 && p.RefundedAmount < p.Amount,
            _ => p.RefundedAmount == 0,
        };
        if (!consistent)
            findings.Add(new(ReconciliationFindingKind.Status, $"The payment is {p.Status} but {M(p.RefundedAmount)} of {M(p.Amount)} is recorded as refunded."));

        var kept = charged ? p.Amount - p.RefundedAmount : 0;
        switch (booking)
        {
            case null:
                findings.Add(new(ReconciliationFindingKind.BookingMissing, "The payment's booking does not exist."));
                break;
            case BookingPhase.Confirmed or BookingPhase.InProgress or BookingPhase.Completed when !charged:
                findings.Add(new(ReconciliationFindingKind.BookingWithoutPayment, $"The booking is {booking} but the payment is {p.Status}."));
                break;
            case BookingPhase.Expired or BookingPhase.AwaitingPayment when kept > 0:
                findings.Add(new(ReconciliationFindingKind.PaymentWithoutBooking, $"{M(kept)} is kept for a booking that is {booking}."));
                break;
        }

        if (processor is null) return findings;
        if (processor.Paid && !charged)
            findings.Add(new(ReconciliationFindingKind.MissedPayment,
                $"The processor took {M(processor.AmountPaid)} but the payment here is {p.Status}. Its webhook probably never arrived: resend it from the processor."));
        else if (!processor.Paid && charged)
            findings.Add(new(ReconciliationFindingKind.ProcessorUnpaid, $"The payment here is {p.Status} but the processor has not been paid."));
        else if (charged)
        {
            if (processor.AmountPaid != p.Amount)
                findings.Add(new(ReconciliationFindingKind.ProcessorAmount, $"The processor took {M(processor.AmountPaid)}; the payment says {M(p.Amount)}."));
            if (processor.AmountRefunded != p.RefundedAmount)
                findings.Add(new(ReconciliationFindingKind.ProcessorRefund, $"The processor returned {M(processor.AmountRefunded)}; the payment says {M(p.RefundedAmount)}."));
        }
        if (processor.Disputed)
            findings.Add(new(ReconciliationFindingKind.ProcessorDispute, "The cardholder disputed this payment with their bank. Answer it at the processor."));
        return findings;
    }
}
