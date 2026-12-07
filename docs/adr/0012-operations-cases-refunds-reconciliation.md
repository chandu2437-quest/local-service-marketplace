# ADR 0012: Operations — support cases, staff refunds, reconciliation and the audit log

Status: accepted (Sprint 6, part 1)

## Context
Blueprint section 12 asks for an operations console: booking exceptions, a dispute queue,
refunds with a reason and (when large) a second approval, an audit log, and payment
reconciliation. Release acceptance: "admin can resolve a case; payment ledger reconciles".

## Decisions
- **A new Operations module** owns support cases and what staff see of the platform
  itself (audit log, events the outbox set aside, feature flags). It depends on the shared
  kernel only: bookings are looked up through `IBookingDirectory`, the audit log through
  `IAuditReader`, set-aside events through `IOutboxMonitor`.
- **A case is about one booking.** Its consumer, a member of its provider, or staff can
  open one; one unresolved case per booking and person (unique index). Only the opener
  and platform staff ever read a case: the other side of the booking does not. Staff take
  a case, reply to the opener, keep internal notes and resolve it with an outcome and a
  text the opener reads. Staff never handle a case they opened as a customer or provider.
  A first answer is due after `Operations:CaseResponseHours` (24); later is shown as overdue.
- **Support handles cases; only admins move money or settle bookings.** Support can read
  everything in the console.
- **Staff refunds** (`IRefundManager`) need an amount and a reason. At or above
  `Payments:RefundApprovalThreshold` (20000 = 200.00) the refund waits for an admin other
  than the one who asked. What waits counts against what can still be refunded. Every
  refund, whoever asks (cancellation, late payment, staff), goes through `PaymentRefunds`
  under a per-booking lock (`IPaymentStore.LockPaymentAsync`), so simultaneous refunds can
  never return more than was paid. The refund request's id is the processor idempotency key.
- **Reconciliation only reports.** A run checks every payment changed in the last
  `Payments:ReconciliationWindowDays` (35), plus those the previous run found wrong:
  payment against its ledger lines, against its booking, and against the processor's own
  record (`IPaymentProcessor.GetChargeStateAsync`; Stripe answers, the sandbox keeps no
  record). Findings belong to their run; the latest run is the current truth. Runs happen
  every `Payments:ReconciliationHours` (24) and when an admin asks. People decide what to
  do about a finding: a missed webhook is resent from Stripe, a dashboard refund or a
  dispute is handled at Stripe.
- **Staff can settle bookings the two sides left open:** cancel a job in progress (full
  refund) or mark a confirmed or started job completed, with a recorded reason. There is
  no separate "no-show" or "disputed" booking status: the staff list flags bookings that
  need a look (unpaid, time passed but never started, started but never completed,
  recently cancelled) and the case carries the dispute.
- **Emails say that something happened, never what was written.** Case and refund events
  carry references and amounts only.
- **Everything staff do is audited** (who, what, reason) and readable in the console.
  Case texts stay in the case, not in the audit log.

## Consequences
- Reconciliation with Stripe makes one API call per payment in the window; a run is
  capped at 2000 payments and says when it was cut short.
- Refunds made on Stripe's dashboard, disputes and missed webhooks are detected, not
  applied automatically.
- Cases cannot yet be opened without a booking (for example about a provider by someone
  who never booked), carry no attachments, and cannot be reassigned other than by another
  member of staff taking them.
- One application instance is still assumed for the scheduled run (as for the outbox).
- Still to come in Sprint 6: reviews, deals, analytics, and paying providers after a job.
