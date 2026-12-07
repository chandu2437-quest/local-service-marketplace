# ADR 0013: Reviews, deals and basic analytics

Status: accepted (Sprint 6, part 2)

## Context
Blueprint: "Only completed bookings qualify for verified reviews", one review per booking,
review moderation; provider growth tools "deal publishing" and "basic analytics"; admin
"revenue reports". Prices may only be computed by the pricing engine (ADR 0006) and one
scope must give one total everywhere (ADR 0008).

## Decisions
- **Reviews are verified by construction.** A new Reviews module accepts a review only
  from the consumer of a booking that is Completed, within `Reviews:WindowDays` (60) of
  the job, once (unique index on the booking). A rating of 1 to 5 and optional text.
  Nobody can edit a review. The author is shown as first name and initial, fixed when
  written. An admin can hide and restore a review with a recorded reason; hidden reviews
  are kept and do not count. The average is computed from published reviews when read.
  Other modules read ratings through `IProviderRatings`.
- **A completed job invites a review** by email (`booking.completed`).
- **A deal is a discount the pricing engine applies, not a second price.** A provider
  puts a percentage (5 to 70) off one published, priced service for up to 90 days; one
  deal per service at a time (unique index). `IServiceOfferManager` asks `IDealManager`
  for the discounts in force and passes them to `IPricingManager.Calculate`, which adds a
  `deal` line after base, adjustments and add-ons and before the provider's minimum. So
  search, comparison, the price page and quotes all show the same discounted total, and
  a quote keeps the deal it was saved with after the deal ends. Offers on customer
  requests are prices the provider states and take no deal.
- **Deals are behind `FeatureFlags:LocalDeals`** (API) and `FEATURE_LOCAL_DEALS` (web):
  on in Development and Staging, off in Production. Off means no endpoints and no discounts.
- **Figures are computed when asked for, from the records themselves.** The provider
  summary and the monthly revenue report read bookings and the payment ledger; nothing is
  stored, so a figure can never disagree with its records. A provider's earnings for a
  completed job are what the customer paid and kept, less the commission frozen on the
  booking (`BookingRules.Earnings`). Months in the revenue report are UTC calendar months.

## Consequences
- Earnings are what a provider earned, not what was paid out: transferring money to
  providers after a job is still not automated and needs the founder's decision on timing.
- Ratings are shown on the storefront only, not yet in search results or comparison.
- Providers cannot reply to a review; they can report a problem with the booking.
- Storefront visits are not counted, so the provider's funnel starts at saved prices.
- Reports load the period's bookings into memory (capped at 20,000 rows): fine for a
  pilot, to be replaced by aggregate queries when volumes grow.
- A deal's percentage applies to add-ons too. A deal cannot be edited: end it and start another.
