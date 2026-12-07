using Marketplace.Modules.Payments.BusinessObjects;

namespace Marketplace.Modules.Payments.Contracts;

/// <param name="OnboardingUrl">Where the owner completes the processor's form; only returned when onboarding was just started and is not finished.</param>
public sealed record PayoutAccountResponse(Guid ProviderId, PayoutStatus Status, string Processor, Uri? OnboardingUrl);

/// <param name="Url">The processor's hosted payment page. Null with the sandbox processor, or when there is nothing left to pay.</param>
public sealed record PaymentPageResponse(string Processor, Uri? Url);

/// <param name="Outcome"><c>succeeded</c> or <c>failed</c>.</param>
public sealed record SimulatePaymentRequest(string? Outcome);

public sealed record WebhookResponse(string Result);

/// <summary>Amounts are integer minor units. Refunds are negative ledger lines.</summary>
public sealed record LedgerLineResponse(Guid Id, LedgerEntryType Type, long Amount, string Currency, string ProcessorReference, DateTimeOffset OccurredAtUtc);

/// <param name="Refundable">What can still be refunded, less what already waits for approval.</param>
/// <param name="ApprovalThreshold">Refunds at or above this amount need a second admin.</param>
public sealed record PaymentDetailsResponse(
    Guid Id, PaymentStatus Status, long Amount, long RefundedAmount, string Currency, string Processor, long Refundable, long ApprovalThreshold,
    IReadOnlyList<LedgerLineResponse> Ledger, IReadOnlyList<RefundResponse> Refunds);

/// <param name="Amount">Integer minor units.</param>
/// <param name="CaseId">The support case this refund settles, if any.</param>
public sealed record RefundRequestBody(long Amount, string? Reason, Guid? CaseId);

public sealed record RejectRefundBody(string? Reason);

public sealed record RefundResponse(
    Guid Id, Guid BookingId, string BookingReference, long Amount, string Currency, string Reason, Guid? CaseId, RefundRequestStatus Status,
    Guid RequestedByUserId, string RequestedByName, DateTimeOffset RequestedAtUtc,
    Guid? DecidedByUserId, string? DecidedByName, DateTimeOffset? DecidedAtUtc, string? DecisionReason);

public sealed record ReconciliationFindingResponse(Guid Id, Guid PaymentId, Guid BookingId, string BookingReference, ReconciliationFindingKind Kind, string Detail);

/// <param name="ProcessorChecked">How many payments the processor was asked about (none with the sandbox processor).</param>
/// <param name="ProcessorUnavailable">The processor stopped answering, so the rest was checked against the ledger only.</param>
/// <param name="Truncated">More payments changed in the window than one run checks.</param>
public sealed record ReconciliationRunResponse(
    Guid Id, DateTimeOffset StartedAtUtc, DateTimeOffset FinishedAtUtc, string Trigger, int PaymentsChecked, int ProcessorChecked,
    bool ProcessorUnavailable, bool Truncated, int FindingCount, long ChargedTotal, long RefundedTotal, string Currency);

/// <param name="Latest">Null until reconciliation has run once.</param>
public sealed record ReconciliationResponse(
    ReconciliationRunResponse? Latest, IReadOnlyList<ReconciliationFindingResponse> Findings, IReadOnlyList<ReconciliationRunResponse> RecentRuns);
