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
- Home page category cards are not links until search exists (Sprint 3).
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

## Sprint 3: Discovery — next

Location, filters, pricing, comparison. Acceptance: same scope and totals.
Before starting, re-run the checks in the README ("Check everything").

## Sprints 4-7 — not started

4 Transactions, 5 Requests, 6 Operations, 7 Pilot.

## Open decisions (founder)

Brand, whether and when to move sign-in to Okta, hosting domains (placeholders `marketplace.example` are in
the Staging and Production settings), commission, refund rules, tax responsibility,
payment capture timing, verification vendor, utility partners.
