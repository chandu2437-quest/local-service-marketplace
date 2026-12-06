# ADR 0011: Customer requests, offers and notifications

Status: accepted (2026-12-06)

## Decision
- **Requests module.** A consumer publishes a request: a category, a description, a ZIP
  code area and optionally a preferred day and a budget. Requests, the providers invited
  to them and offers are marketplace records (like quotes and bookings), not tenant rows;
  the managers decide who sees what. Behind `FeatureFlags:CustomerRequests` (on in
  Development and Staging, off in Production); the web app has the matching
  `FEATURE_CUSTOMER_REQUESTS`.
- **Matching.** On publishing, up to `Requests:InitialMatchCount` (5) providers are
  invited: publicly listed, serving the area, with a published service of the category,
  and not the consumer's own business. Verified providers come first, then the nearest.
  After `ExpandAfterHours` (24) without any offer the same number again are invited, up
  to `MaxMatchCount` (15). A request nobody can serve stays open and is matched when
  someone can.
- **What a provider sees.** Only requests it was invited to: the job, the area, the
  preferred day and the budget. Never who asked, their contact details, an address, or
  other providers' offers. Only owners act on requests.
- **Offers.** A whole price for one of the provider's published services of that
  category, what is included and excluded, a job length and a validity date (at most
  `MaxOfferValidDays`, 14). A provider needs payouts set up to send one, because an
  accepted offer is booked and paid online. Terms never change; an unanswered offer can be
  withdrawn and replaced.
- **Only one accepted offer.** Accepting runs in a transaction and the database has a
  unique index allowing one `Accepted` offer per request, so two acceptances at the same
  moment cannot both succeed. Accepting the same offer again returns the same result.
- **An accepted offer becomes a quote.** `IServiceOfferManager.QuoteAgreedPriceAsync`
  freezes the offered amount (through `IPricingManager.Stated`) as a quote valid until the
  offer's date, and the consumer books it through the normal checkout. This also makes
  quote-only services bookable. The slot list takes the quote so times fit the agreed job
  length.
- **Releasing.** Until it is booked the consumer may let go of the accepted offer and
  choose another. A quote row never changes, so Bookings asks `IQuoteUseGuard` (answered
  by Requests) before holding or booking a price that came from an offer: it works only
  while that offer is the accepted one.
- **Lifecycle.** Open → Matched → OffersReceived → Accepted → Booked, or Withdrawn /
  Expired. Requests stay open `OpenDays` (7). Deadlines are applied when a request is read
  or changed, and by a sweep every `SweepSeconds` for those nobody looks at. When the
  booking of an accepted offer is confirmed the request becomes Booked and the competing
  offers are closed ("after confirmation", as the blueprint says).
- **Outbox dispatcher.** A background service delivers outbox events every
  `Outbox:PollSeconds` to every `IOutboxHandler`, as the system actor, one unit of work per
  event. A failure is retried with a doubling wait and set aside after `MaxAttempts`; only
  the kind of failure is stored. Events queued before the dispatcher existed are marked
  handled by the migration.
- **Notifications module.** Emails through `IEmailSender` for: invited to a request, new
  offer, offer accepted, offers closed, booking confirmed, booking cancelled. Event
  payloads carry the names, times and references a message needs and never an address.
  Each person gets each message of an event once (`notifications.Deliveries`).
  `Notifications:SiteUrl` supplies links.

## Consequences
- One instance of the application is assumed: events are not claimed against a second
  dispatcher. Running several instances needs row claiming first.
- Delivery is at least once: a crash between sending an email and recording it can send
  that email twice.
- Not built: photos, messages between consumer and provider, contact preferences, opting
  out of emails, SMS, in-app notifications, a staff view of requests, suggested times in
  offers, and showing a provider how far away a request is.
- How many providers to invite, how long requests and offers last and the limit of open
  requests per consumer are settings with defaults the founder has not reviewed.
