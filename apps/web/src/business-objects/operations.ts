import type { components } from "@/data-objects/api";

export type SupportCase = components["schemas"]["CaseResponse"];
export type CaseKind = components["schemas"]["CaseKind"];
export type CaseStatus = components["schemas"]["CaseStatus"];
export type CaseOutcome = NonNullable<components["schemas"]["CaseOutcome"]>;
export type StaffBooking = components["schemas"]["StaffBookingResponse"];
export type BookingAttention = components["schemas"]["BookingAttention"];
export type PaymentDetails = components["schemas"]["PaymentDetailsResponse"];
export type Refund = components["schemas"]["RefundResponse"];
export type RefundStatus = components["schemas"]["RefundRequestStatus"];
export type Reconciliation = components["schemas"]["ReconciliationResponse"];
export type FindingKind = components["schemas"]["ReconciliationFindingKind"];
export type AuditEntry = components["schemas"]["AuditEntryResponse"];

type Tone = "neutral" | "positive" | "attention" | "critical";

/** What a person can report about a booking, in the words they would use. */
export const caseKinds: { value: CaseKind; label: string }[] = [
  { value: "NoShow", label: "Nobody turned up" },
  { value: "Quality", label: "The work was not what was agreed" },
  { value: "Payment", label: "A charge or refund looks wrong" },
  { value: "Safety", label: "Something felt unsafe" },
  { value: "Other", label: "Something else" },
];

export const caseKindLabel = (kind: CaseKind): string => caseKinds.find((k) => k.value === kind)?.label ?? kind;

const caseStatusWords: Record<CaseStatus, string> = { Open: "Waiting for support", InProgress: "Being handled", Resolved: "Resolved" };
export const caseStatusLabel = (status: CaseStatus): string => caseStatusWords[status];
export const caseStatusTone = (status: CaseStatus): Tone => (status === "Resolved" ? "positive" : status === "InProgress" ? "neutral" : "attention");

export const caseOutcomes: { value: CaseOutcome; label: string }[] = [
  { value: "Refunded", label: "Money was refunded" },
  { value: "ProviderWarned", label: "The provider was warned" },
  { value: "ListingSuspended", label: "The listing was suspended" },
  { value: "NoAction", label: "No action was needed" },
  { value: "Other", label: "Something else" },
];

export const caseOutcomeLabel = (outcome: CaseOutcome): string => caseOutcomes.find((o) => o.value === outcome)?.label ?? outcome;

const attentionWords: Record<BookingAttention, string> = {
  None: "",
  AwaitingPayment: "Waiting for payment",
  NotStarted: "Time passed, never started",
  NotCompleted: "Started, never completed",
  RecentlyCancelled: "Cancelled recently",
};
export const attentionLabel = (attention: BookingAttention): string => attentionWords[attention];
export const attentionKinds = (Object.keys(attentionWords) as BookingAttention[]).filter((kind) => kind !== "None");

const refundStatusWords: Record<RefundStatus, string> = { PendingApproval: "Waiting for a second admin", Completed: "Refunded", Rejected: "Rejected" };
export const refundStatusLabel = (status: RefundStatus): string => refundStatusWords[status];
export const refundStatusTone = (status: RefundStatus): Tone => (status === "Completed" ? "positive" : status === "Rejected" ? "neutral" : "attention");

const findingWords: Record<FindingKind, string> = {
  LedgerCharge: "Ledger and payment disagree on the charge",
  LedgerRefund: "Ledger and payment disagree on refunds",
  Status: "Payment status contradicts its amounts",
  BookingMissing: "Payment without a booking record",
  BookingWithoutPayment: "Booking went ahead without payment",
  PaymentWithoutBooking: "Money kept for a booking that did not happen",
  MissedPayment: "Paid at the processor, not recorded here",
  ProcessorUnpaid: "Recorded as paid, not paid at the processor",
  ProcessorAmount: "Processor took a different amount",
  ProcessorRefund: "Processor refunded a different amount",
  ProcessorDispute: "Disputed with the cardholder's bank",
};
export const findingLabel = (kind: FindingKind): string => findingWords[kind];

/** Refunds at or above the threshold wait for a second admin. */
export const refundNeedsSecondAdmin = (amountMinor: number, thresholdMinor: number): boolean => amountMinor >= thresholdMinor;

/** Staff work across providers' time zones, so staff pages show one fixed zone: the pilot region's. */
export const staffTimeZone = "America/Chicago";

export function formatDateTime(utc: string | null | undefined): string {
  if (!utc) return "";
  return new Intl.DateTimeFormat("en-US", { dateStyle: "medium", timeStyle: "short", timeZone: staffTimeZone }).format(new Date(utc));
}

const auditWords: Record<string, string> = {
  "booking.created": "Booking created",
  "booking.cancelled": "Booking cancelled",
  "booking.started": "Job started",
  "booking.completed": "Job completed",
  "refund.requested": "Refund requested",
  "refund.issued": "Refund issued",
  "refund.rejected": "Refund rejected",
  "case.opened": "Case opened",
  "case.taken": "Case taken",
  "case.replied": "Reply sent",
  "case.note_added": "Internal note added",
  "case.resolved": "Case resolved",
  "payments.reconciled": "Reconciliation run",
  "review.published": "Review published",
  "review.hidden": "Review hidden",
  "review.restored": "Review restored",
  "deal.created": "Deal started",
  "deal.ended": "Deal ended",
  "outbox.retried": "Failed event retried",
  "user.platform_role_changed": "Staff role changed",
  "provider.created": "Business created",
  "provider.profile_updated": "Business profile updated",
  "provider.payout_onboarding": "Payout setup started",
  "provider.payout_status": "Payout status changed",
};

/** A readable name for an audit action; unknown actions show as recorded. */
export const auditActionLabel = (action: string): string => auditWords[action] ?? action;

/** The extra facts of an audit entry as "name: value" pairs, however they were recorded. */
export function auditFacts(dataJson: string | null | undefined): { name: string; value: string }[] {
  if (!dataJson) return [];
  try {
    const data: unknown = JSON.parse(dataJson);
    if (data === null || typeof data !== "object" || Array.isArray(data)) return [];
    return Object.entries(data as Record<string, unknown>)
      .filter(([, value]) => value !== null && value !== "")
      .map(([name, value]) => ({ name, value: typeof value === "object" ? JSON.stringify(value) : String(value) }));
  } catch {
    return [];
  }
}

export const adminSections: { href: string; label: string }[] = [
  { href: "/admin", label: "Providers" },
  { href: "/admin/bookings", label: "Bookings" },
  { href: "/admin/cases", label: "Cases" },
  { href: "/admin/payments", label: "Payments" },
  { href: "/admin/requests", label: "Requests" },
  { href: "/admin/reviews", label: "Reviews" },
  { href: "/admin/reports", label: "Reports" },
  { href: "/admin/audit", label: "Audit log" },
  { href: "/admin/system", label: "System" },
];
