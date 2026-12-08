# Implementation progress

Updated: 2026-11-30

## Sprint 1: Foundation — complete

Blueprint acceptance: *repo, CI, auth, roles, DB migrations, seed; tenant isolation tests.*

| Criterion | Evidence |
|---|---|
| Repo | Modular monolith with layered folders; ADRs 0001-0005 |
| CI | `.github/workflows/ci.yml`: API build + tests, web lint/typecheck/tests/build, end-to-end |
| Auth | ASP.NET Core Identity accounts (registration, password sign-in, lockout, authenticator MFA), API-issued JWTs, encrypted httpOnly web session; Okta switch is configuration |
| Roles | Guest, consumer, provider Owner/Staff, Support, Admin (MFA-gated); roles stored in the database |
| DB migrations | `InitialFoundation` (11 tables in `identity`, `providers`, `catalog`, `platform`; spatial index on service areas) and `LocalIdentityAccounts` (4 sign-in account tables) |
| Seed | Reference data (provider types, pricing models) + sample data: 7 users with sign-in accounts, 3 providers, 5 categories; idempotent |
| Tenant isolation tests | `tests/Integration/TenantIsolationTests.cs`, API level and database-context level |

Also delivered: versioned category input schemas and pricing models as data, audit log,
outbox table, ProblemDetails with stable codes, rate limiting, security headers, health
checks, OpenAPI contract with drift check, generated TypeScript client, responsive web
shell (home, sign-in, registration, account, two-step sign-in setup, businesses, admin)
with loading, empty and error states.

Test counts on 2026-11-30: 34 unit, 59 integration, 17 web unit, 36 end-to-end
(18 scenarios on desktop and mobile, with axe accessibility checks).

### Known limits carried forward

- Sign-in uses ASP.NET Core Identity. Password reset, changing email and refresh tokens
  are not built yet (ADR 0004).
- Rate limiting keys on client address; behind the web server it must use the forwarded
  address or the user before the pilot (ADR 0004).
- Admin lists are capped (default 50, max 200) with search but without cursor paging yet.
- Members are added by the email of someone who has already signed in; email invitations
  come with notifications (Sprint 5).
- The outbox table exists; its dispatcher arrives with notifications (Sprint 5).
- CI's end-to-end job failed one mobile test on the Sprint 1 push (header overflow); fixed in
  Sprint 2 with a test, pending confirmation on the next push.

## Sprint 2: Supply — complete

Blueprint acceptance: *onboarding, verification, catalog, storefront; publish verified provider.*

| Criterion | Evidence |
|---|---|
| Onboarding | Create a business, four-step checklist (description, service area, verification details, first published service), drafts saved at every step, submit for review |
| Verification | Admin approves or rejects with a recorded reviewer and reason; rejected providers see the reason and resubmit; suspend and reinstate; all audited |
| Catalog | Provider services per category with data-driven price rules, immutable price versions, publish/archive, server-side price preview (ADR 0006) |
| Storefront | Public page per provider with verified badge, service area, menu and "from" prices; former addresses keep working |
| Publish verified provider | `SupplyTests.Provider_onboards_is_verified_and_becomes_publicly_listed` (API) and the journey in `tests/E2E/specs/supply.spec.ts` (browser) |

Also delivered: category inventory counts on the home page, admin provider search,
migration `SupplyServicesAndOnboarding`, sample service menus for the three sample providers.

Test counts on 2026-11-30: 45 unit, 72 integration, 73 web unit, 60 end-to-end
(30 scenarios on desktop and mobile).

### Moved or not built

- Payout onboarding and availability (onboarding step 5 in the blueprint) move to Sprint 4
  with payments and slots. Until then nothing can be booked or paid.
- Logo and photo uploads need object storage, type/size checks and malware scanning; not built.
- Geocoding uses a sandbox list of 17 Irving and nearby Dallas-Fort Worth ZIP codes.
- Storefront QR code and "preview before publishing" are not built; the owner sees the
  storefront once the business is active.
- A service stays on the category schema version it was created with; moving services to a
  newer schema version is not built.
- End-to-end tests add providers to the development database on every run; there is no
  reset script yet.

## Sign-in hardening (between Sprints 2 and 3) — complete

Requested by the product owner: email confirmation and fuller two-step sign-in.

- Email confirmation with a 6-digit code before first sign-in; resend; guess protection.
- Two-step sign-in by authenticator app (with QR code) or emailed code; eight one-time
  recovery codes; turning it off with password and code.
- `IEmailSender` with a sandbox adapter and a development-only mailbox (API and web page).
- Migration `EmailConfirmationAndTwoStepMethods`; existing accounts were marked confirmed.

- Sign-up and sign-in validation: guessable passwords refused, all problems reported at
  once, confirm password, show/hide, instant checks in the browser, clearer messages.

Test counts on 2026-11-30: 84 unit, 87 integration, 116 web unit, 68 end-to-end.

Open: password reset, changing email, and a support process for people locked out of
two-step.

### Preview deployment (2026-11-30)

Requested by the product owner: deploy to Azure before a domain exists.

- Staging preview on Azure App Service in `marketplace-rg` (West US 3), with the
  fictional sample data: `infra/azure/deploy.sh`, `infra/docker/*.Dockerfile`, ADR 0007.
- Real email through Azure Communication Services (`AzureEmailSender`), chosen by
  `Email:Provider`; the sandbox adapter remains the local default.
- `grant-platform-role EMAIL ROLE` command to appoint the first admin of a deployment.
- Live at https://marketplace-web-066199d2.azurewebsites.net (checked: home, sign-in,
  admin redirect, API closed to the public). Sign-up email delivery not yet tried.

Open before real users: custom sender domain, managed identity and private endpoint for
SQL, client address forwarding for rate limits, a Production deployment.

## Sprint 3: Discovery — complete

Blueprint acceptance: *location, filters, pricing, comparison; same scope and totals.*

Before starting, Sprint 2's acceptance was re-verified: all unit, integration and
end-to-end tests passed in CI on the commit Sprint 3 started from.

| Acceptance | Evidence |
|---|---|
| A guest sets a location and sees who comes there | `DiscoveryTests.Only_providers_whose_area_covers_the_place...`, `Resolves_postal_codes_and_cities...`; e2e `only providers who come to the place are listed` |
| The same scope gives the same total in search, comparison and quote | `DiscoveryTests.Guest_searches_compares_and_saves_a_quote_with_the_same_total_everywhere`; e2e `a guest picks a location, compares two providers...` |
| Filters and sorting; quote-only listings kept out of the price order | `DiscoveryTests.Filters_by_provider_type...`, `Pages_with_a_cursor...`; `SearchRulesTests` |
| Comparison of like with like, at most three | `DiscoveryTests.Comparison_is_capped_and_only_compares_like_with_like` |
| A quote is a snapshot that survives price changes and expires | `DiscoveryTests.A_quote_keeps_its_price_after_the_provider_changes_theirs`; `QuoteSnapshotTests` |
| Search by synonym and provider name | `DiscoveryTests.Text_search_finds_services_by_synonym...`; `TextSearchRulesTests` |
| Nothing unpublished or unapproved is discoverable | `DiscoveryTests.Providers_that_are_not_public_and_services_that_are_not_published_never_appear` |

Delivered:

- Discovery module (ADR 0008): `GET /v1/locations`, `/search`, `/services/search`,
  `/services/compare`, `/services/{id}`; `POST /v1/services/{id}/price`, `/quotes`;
  `GET /v1/quotes/{id}`.
- `IProviderLocator` (service-area lookup by geography distance), `IServiceOfferManager`
  (one scope priced for many services), quote snapshots in the Pricing module.
- Migration `DiscoveryQuotes`. Settings `Discovery:*` and `Pricing:QuoteValidMinutes`.
- Web: location chooser, text search, results with job questions, filters and sorting,
  comparison (scrolls sideways on phones with fixed attribute names), price page with
  extras, saved price page. Home cards and storefront services link into them.

Test counts on 2026-12-01: 105 unit, 100 integration, 127 web unit, 86 end-to-end.

Open: rating and availability filters (Sprints 6 and 4), requests for quote-only services
(Sprint 5), tax and fees (founder decision), a real geocoder, saved providers and a list
of a consumer's quotes, search performance testing (Sprint 7). Not yet deployed to the
Azure preview.

## Sprint 4: Transactions — complete

Blueprint acceptance: *slots, holds, booking, payment sandbox; concurrent booking test.*

Before starting, Sprint 3's acceptance was re-verified: all unit, integration and
end-to-end tests passed locally on the Sprint 3 commit (it had not been pushed, so CI had
not run on it).

| Acceptance | Evidence |
|---|---|
| Two concurrent users cannot reserve one slot | `BookingTests.Concurrent_holds_for_the_same_slot_give_it_to_exactly_one_person` (ten at once, one wins), `A_held_slot_cannot_be_taken_until_the_hold_expires` |
| Consumer books without a duplicate booking or charge | `BookingTests.A_retried_booking_request_returns_the_same_booking_and_one_payment`, `Webhooks_are_verified_and_each_event_is_applied_once` |
| Booking confirmed from a verified webhook, not the browser | `BookingTests.Consumer_holds_a_slot_books_pays_and_the_provider_carries_out_the_job`; e2e `a customer books a time, pays in the sandbox...` |
| Hold expired before payment: no double booking, refund | `BookingTests.An_unpaid_booking_loses_its_slot_and_a_late_payment_is_refunded_when_someone_else_has_it` |
| Slots from working hours, travel gap and time off | `ScheduleRulesTests`; `BookingTests.Working_hours_and_time_off_decide_what_is_offered` |
| Only valid transitions by role and state | `BookingRulesTests`; `BookingTests.Bookings_are_visible_only_to...`, `Cancelling_*` |
| Private address encrypted and withheld until confirmed | `AddressProtectorTests`; `BookingTests.The_service_address_is_stored_encrypted` |

Delivered:

- Bookings and Payments modules (ADR 0009). Migration `BookingsAndPayments`.
- API: `GET /v1/services/{id}/slots`; `POST /v1/holds`, `DELETE /v1/holds/{id}`;
  `POST, GET /v1/bookings`, `GET /v1/bookings/{id}`, `POST .../cancel`; provider calendar,
  time off, job start and complete, payout onboarding; `POST /v1/webhooks/payments`; a
  sandbox-only endpoint that plays the processor.
- Web: checkout (time and address), sandbox payment page, booking page, "Your bookings",
  and the provider's calendar page (online payments, upcoming jobs, working hours, time off).
- New deploy-time secrets: `Payments:WebhookSecret`, `Bookings:AddressEncryptionKey`
  (the deploy script generates and keeps both).

Test counts on 2026-12-01: 137 unit, 119 integration, 136 web unit, 94 end-to-end.

Open: a real payment processor (production refuses to start with the sandbox), payouts,
partial refunds, disputes and reconciliation (Sprint 6), notifications from the outbox
(Sprint 5), rescheduling, tax and fees, refund policy details (founder decisions). Not yet
deployed to the Azure preview.

## Between sprints: Stripe adapter and decisions (2026-12-02)

- **Stripe** is available as `Payments:Provider = Stripe` (ADR 0010): hosted Checkout for
  consumers, Connect Express onboarding for providers, signed webhooks, refunds. Staging
  still runs the sandbox until `infra/azure/deploy.sh use-stripe` is given test-mode keys.
  It has not been tried against Stripe itself yet. Production can now start once it has
  live Stripe keys and real email.
- **Decided by the founder:** 8% commission, free cancellation up to 24 hours before the
  job, 10-minute holds and 2 hours' minimum notice stay as they are (all are settings).
  `main` stays unprotected (private repository on GitHub's free plan); branches, pull
  requests and green checks before merging remain a convention.
- **Still open:** signing up on the live preview with a real email address (the founder
  will try it).

Test counts on 2026-12-02: 158 unit, 124 integration, 136 web unit, 94 end-to-end.

## Sprint 5: Requests — complete

Blueprint acceptance: *matching, offers, notifications; only one accepted offer.*

Before starting, Sprint 4's acceptance was re-verified: pull request #2 (Stripe) passed
all CI jobs on the Sprint 4 code and was merged.

| Acceptance | Evidence |
|---|---|
| Only one accepted offer | `RequestTests.A_request_gets_offers_and_exactly_one_can_be_accepted_booked_and_paid` (ten acceptances of two offers at once, one accepted; unique index `UX_Offers_OneAcceptedPerRequest`) |
| Matching: a few qualified providers, widened when nobody answers | `RequestTests.An_unanswered_request_is_widened...`, `A_request_nobody_can_serve_yet...`; `RequestRulesTests.Verified_providers_are_invited_first...` |
| Request receives offers; providers never see who asked | Same first test; e2e `a customer posts a request, accepts a provider's offer and books it` |
| Offers expire and cannot change once accepted; consumer can withdraw before acceptance | `RequestTests.Offers_can_be_declined_withdrawn_and_expire...`; `RequestRulesTests` (lifecycle) |
| Accepted offer kept until it runs out or is released | `RequestTests.Releasing_the_accepted_offer_stops_its_price_being_booked...` |
| Notifications from the outbox, once each, retried on failure | `RequestTests` (emails asserted), `An_event_that_keeps_failing_is_retried_then_set_aside...`; `NotificationTemplatesTests` |

Delivered:

- Requests and Notifications modules and the outbox dispatcher (ADR 0011). Migration
  `RequestsOffersAndNotifications`.
- API: `POST, GET /v1/requests`, `GET /v1/requests/{id}`, `POST .../withdraw`,
  `POST /v1/requests/{id}/offers`; `POST /v1/offers/{id}/accept`, `/decline`, `/release`;
  provider opportunities (list, details, dismiss) and offer withdrawal. The slot list
  accepts `quoteId`.
- Web: post a request, compare and accept offers, "Your requests", and for businesses
  "Requests from customers" with the offer form. Links from the home page, quote-only
  search results, the account page and the business page.
- Emails about requests, offers and bookings (booking emails were left open in Sprint 4).
- New settings `Requests:*`, `Outbox:*`, `Notifications:SiteUrl` (set by the deploy
  script) and the web's `FEATURE_CUSTOMER_REQUESTS`.

Test counts on 2026-12-06: 187 unit, 131 integration, 140 web unit, 98 end-to-end.

Open: messages between consumer and provider, photos, email opt-out and SMS, a staff view
of requests, more than one application instance (ADR 0011); the request settings are
defaults for the founder to review.

## Sprint 6: Operations — complete

Blueprint acceptance: *admin, refunds, reviews, deals, analytics; audit and reconciliation.*

Before starting, Sprint 5's acceptance was re-verified: all checks passed on `main`
(CI run for pull request #3) and the unit and integration tests were re-run locally.

### Part 1: cases, refunds, reconciliation, audit log, admin console — complete

| Acceptance | Evidence |
|---|---|
| Admin can resolve a case | `OperationsTests.A_reported_problem_is_taken_answered_refunded_and_resolved`; e2e `a customer reports a problem and staff answer, refund and resolve it` |
| Refunds need amount and reason; large ones a second admin | `OperationsTests.Large_refunds_wait_for_a_second_admin...`, `Simultaneous_refunds_cannot_return_more_than_was_paid` |
| Payment ledger reconciles | `OperationsTests.Reconciliation_passes_honest_books_and_reports_what_does_not_add_up`, `With_stripe_reconciliation_finds_a_missed_webhook...`; `ReconciliationRulesTests` |
| Audit: staff actions recorded and readable | Same tests (audit assertions); e2e `an admin checks the books, reads the audit log and finds any booking` |
| Booking exceptions; support restricted by role | `OperationsTests.Staff_find_any_booking_see_what_needs_attention_and_an_admin_can_settle_it` |

Delivered (ADR 0012): Operations module; migration `OperationsCasesRefundsAndReconciliation`;
API under `/v1/cases` and `/v1/admin/*` (bookings, cases, refunds, reconciliation, requests,
audit, outbox dead letters, feature flags); admin console sections Bookings, Cases, Payments,
Requests, Audit log and System; "Report a problem" on a booking and "Your reports";
emails for cases and staff refunds. New settings `Operations:CaseResponseHours`,
`Payments:RefundApprovalThreshold`, `Payments:ReconciliationHours`,
`Payments:ReconciliationWindowDays` (defaults for the founder to review).

Test counts on 2026-12-07: 227 unit, 138 integration, 146 web unit, 104 end-to-end.

### Part 2: reviews, deals, analytics — complete

| Acceptance | Evidence |
|---|---|
| Verified reviews: completed bookings only, one per booking, moderated | `ReviewsDealsReportsTests.Only_the_customer_of_a_completed_booking_can_review_it_once_and_an_admin_can_hide_it`; `ReviewRulesTests`; e2e `a customer reviews a completed job...` |
| Deals lower every price of their service; saved prices never change | `ReviewsDealsReportsTests.A_deal_lowers_every_price_of_its_service_while_it_runs_and_saved_prices_never_change`; `DealRulesTests`; e2e `a business runs a deal that customers see, then ends it` |
| Analytics agree with bookings and the ledger | `ReviewsDealsReportsTests.Figures_for_a_provider_and_for_the_marketplace_follow_from_bookings_and_the_ledger`; `BookingRulesTests` (earnings); e2e `staff read the monthly report` |

Delivered (ADR 0013): Reviews module; deals in Catalog applied by the pricing engine;
provider summary and monthly revenue report; migration `ReviewsAndDeals`. Web: review on
the booking page, reviews and deals on the storefront, "Deals near you", deal management
and "How you are doing" for businesses, admin Reviews and Reports. New settings
`Reviews:WindowDays`, `FeatureFlags:LocalDeals` now on in Development and Staging, web
`FEATURE_LOCAL_DEALS`. Also fixed: drop-down fields lost the chosen option after a
rejected submit.

Test counts on 2026-12-07: 246 unit, 142 integration, 151 web unit, 110 end-to-end.

### Open after Sprint 6

Paying providers after a job (transfers), which needs the founder's decision on when;
ratings in search results; provider replies to reviews; storefront visit counts; cases
without a booking and attachments on cases; more than one application instance for
scheduled work. The settings added in this sprint are defaults for the founder to review.

## Scoutzo direction (from 2026-12-07)

The founder redirected the product: one place where people decide on any local service with few
clicks (prices, ratings, photos, recent work), with AI help inside the pages. Built one small pull
request at a time; the Sprint 7 pilot checks wait behind it.

| Piece | Status |
|---|---|
| 1 Name: Scoutzo Services | Done (#7) |
| 2 More categories: Moving and Catering (by quote), Photography (instant price), six fictional businesses | Done |
| 3 Outside listings in search (licensed source, behind an interface) | Next; needs a Google Maps Platform key to switch on |
| 4 Claim your business | |
| 5 Richer profiles: photos, recent work, Instagram and website links | Needs photo storage |
| 6 Decide at a glance: ratings, photos, verification in results and comparison | |
| 7 AI help inside search, results, business pages and comparison | Needs an Anthropic API key |
| 8 Itemized quotes and My Plans | |

Piece 2 notes: categories stay data (`CatalogSeeder`); new ones are appended so existing databases keep
their order, and each sample business is seeded only if it has no service yet. Questions for quote-only
categories are optional so listings show before any form is filled. `DemoIds.Providers.All` drives the
hours and payout seeders. Test: `DiscoveryTests.Movers_and_caterers_are_listed_for_a_quote...`.

## Sprint 7: Pilot — next

Before starting, re-run the checks in the README ("Check everything").

7 Pilot.

## Open decisions (founder)

Decided: the product is called **Scoutzo Services** (2026-12-07; `Brand.Name` in the API, `brandName` in the web app).
The repository, namespaces and Azure resource names keep "marketplace".

Whether and when to move sign-in to Okta, hosting domains (placeholders `marketplace.example` are in
the Staging and Production settings), refund rules beyond the 24-hour window, tax
responsibility, when providers are paid after a job, verification vendor, utility partners.
