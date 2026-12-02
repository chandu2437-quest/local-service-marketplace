# ADR 0010: Stripe as the real payment processor

Status: accepted (2026-12-02)

## Context
ADR 0009 put payments behind `IPaymentProcessor` with a sandbox adapter, and Production
refuses to start with the sandbox. The blueprint names Stripe Connect. The founder asked
for the Stripe adapter to be built (2026-12-02).

## Decision
- **`Payments:Provider = Stripe`** selects `StripePaymentProcessor`. It talks to Stripe's
  REST API directly through one typed `HttpClient` (six calls), pinned to an API version,
  so there is no SDK dependency and the adapter is tested against a stand-in handler.
- **Consumers pay on Stripe's hosted Checkout page.** No card details reach the
  marketplace and the web app loads no Stripe script. The "intent" stored on a payment is
  the Checkout Session id. `GET /v1/payments/bookings/{bookingId}/page` gives the booking's
  consumer the page address; the web pay page links to it. With the sandbox the address is
  null and the web app's own sandbox page is used, as before.
- **Bookings are still confirmed only by a signed event.** Stripe signs
  `Stripe-Signature: t=...,v1=...` over `timestamp.payload`; signatures older than five
  minutes are refused. `checkout.session.completed` (paid) and
  `checkout.session.async_payment_succeeded` mean paid; `checkout.session.expired` and
  `checkout.session.async_payment_failed` mean failed. A declined card leaves the session
  open, so it is not a failure. Other genuine events are acknowledged and ignored.
  Coming back to the success address confirms nothing.
- **Sessions last 31 minutes** (Stripe's minimum is 30), longer than the 10-minute hold.
  Paying after the hold ran out follows ADR 0009: confirmed if the time is still free,
  otherwise refunded at once.
- **Money is charged on the platform account** and tagged with the booking
  (`transfer_group`). Nothing is sent to the provider at payment time, so a cancellation
  refund never has to claw money back. Transferring the provider's share after the job,
  less the commission frozen on the booking, is the payout work of Sprint 6.
- **Providers onboard as Connect Express accounts** with the `transfers` capability.
  Starting onboarding returns Stripe's hosted form address (`onboardingUrl`); starting
  again resumes the same account. A provider is Ready when Stripe reports details
  submitted, payouts enabled and transfers active. While an account is Pending, reading
  the payout account asks Stripe and stores the answer, so returning from the form is
  enough and no second (Connect) webhook endpoint is needed yet.
- **A payout account counts only for the processor that opened it.** Sandbox accounts do
  not make a provider bookable under Stripe, or the other way round.
- **Keys must match the environment.** Outside Production a live key is refused at
  startup; in Production a test key is. `Payments:StripeSecretKey`,
  `Payments:WebhookSecret` (the endpoint's `whsec_...`) and `Payments:ReturnBaseUrl` are
  supplied at deploy. `infra/azure/deploy.sh use-stripe` asks for the two secrets without
  echoing them; `use-sandbox` goes back.
- **Failures.** Any refusal or outage from Stripe becomes 502
  `payment.processor_unavailable`; a booking is not created without its session. Only
  Stripe's error type, code and request id are logged, never its messages or what was sent.

## Consequences
- Not yet tried against Stripe itself: that needs the founder's Stripe account in test
  mode. The request shapes follow Stripe's documented API and are covered by tests against
  a stand-in, which is not proof that Stripe accepts them.
- The Checkout Session is created inside the booking transaction, which holds the
  provider's calendar lock (ADR 0009); the client times out after 15 seconds to bound it.
- An account that Stripe later restricts stays Ready here until `account.updated` is
  handled; that, transfers, payouts, partial refunds and disputes belong to Sprint 6.
- Unpaid sessions are not expired early when a booking is cancelled; a payment that still
  arrives is refunded by the existing late-payment rule.
- Seeded sample providers have sandbox payout accounts, so on a host switched to Stripe
  they cannot be booked until their owners onboard with Stripe.
- Payments begun with one processor cannot be paid or refunded through another, so switch
  a host between processors only when it holds no open bookings that matter (the preview's
  sample data does not).
