# ADR 0009: Bookings, holds and sandbox payments

Status: accepted (2026-12-01)

## Decision
- **Two modules.** Bookings owns provider calendars, slots, holds and bookings. Payments
  owns payments, the ledger, payout onboarding and processor webhooks. Bookings calls
  Payments through its managers; Payments reports outcomes back through
  `IPaymentOutcomeHandler` (a SharedKernel contract), so neither depends on the other in a
  circle.
- **One capacity resource per provider.** A provider sets weekly working hours (local
  time), a travel gap between jobs and time off. Offered start times are computed, never
  stored: inside working hours, on a fixed grid, not at short notice, not too far ahead,
  and clear of live bookings, unexpired holds (each with the travel gap) and time off.
- **Two people cannot get one slot.** Everything that takes or frees a provider's time
  runs in a transaction that first takes a SQL Server application lock for that provider
  (`sp_getapplock`, transaction-owned), then re-checks for clashes and writes. Holds last
  `Bookings:HoldMinutes`; an expired hold or an unpaid booking past its deadline stops
  occupying time immediately, without waiting for a clean-up job.
- **No duplicate booking or charge.** `POST /v1/bookings` requires an `Idempotency-Key`;
  the key is stored per person and action, and a retry (even a concurrent one) returns the
  first booking. The processor is asked with a key derived from the booking id. Each
  webhook event id is stored once; the ledger has a unique index per processor reference.
- **Bookings are confirmed by the processor's signed event**, never by the browser coming
  back from a payment page. Events are verified (HMAC-SHA256), applied once, and ignored
  when they arrive out of order (a late "failed" cannot undo a payment).
- **Paying too late.** If payment succeeds after the deadline, the booking is confirmed
  only if its time is still free; otherwise it stays expired and the payment is refunded
  at once. A booking is never double-booked to honour a late payment.
- **Lifecycle.** PaymentPending -> Confirmed -> InProgress -> Completed, or Expired /
  Cancelled; the payment has its own status. Consumers cancel before the job starts
  (refunded in full when at least `Bookings:FreeCancellationHours` ahead); providers and
  admins cancel with a reason and always refund. Only the provider starts and completes.
- **Private addresses.** The service address and access instructions are encrypted with
  AES-256-GCM (`Bookings:AddressEncryptionKey`) and shown to the provider only once the
  booking is confirmed.
- **Bookable only when payable.** A service takes online bookings once its provider has
  working hours and has finished payout onboarding with the processor.
- **Sandbox processor.** `Payments:Provider = Sandbox` moves no money and collects no card
  details; a sandbox page lets the consumer choose the outcome, which is delivered through
  the same signed-webhook path a real processor uses. Production refuses to start with it.
- The commission rule in force (`Payments:CommissionBasisPoints`) is frozen on each booking.
  Booking events are written to the outbox for Sprint 5's notifications.

## Consequences
- The address key must never change once bookings exist; the deploy script generates it
  once and keeps it. Losing it makes stored addresses unreadable.
- Expiry is evaluated when data is read or written, not by a background job; rows are
  marked Expired the next time they are touched.
- Refund amounts for late consumer cancellations, the commission rate, tax and payout
  timing are still founder decisions; payouts themselves, partial refunds, disputes and
  reconciliation arrive in Sprint 6.
- Rescheduling, recurring bookings and multiple staff calendars are not built.
- A real processor (Stripe Connect) needs its own adapter behind `IPaymentProcessor`,
  hosted payment and onboarding pages, and its own webhook event mapping.
