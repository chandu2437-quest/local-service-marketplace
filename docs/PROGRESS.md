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

- Sign-in uses ASP.NET Core Identity. Email confirmation, password reset, turning MFA
  off and refresh tokens are not built yet (ADR 0004); they need the email adapter.
- Rate limiting keys on client address; behind the web server it must use the forwarded
  address or the user before the pilot (ADR 0004).
- Admin lists are capped (default 50, max 200) without cursor paging yet.
- Members are added by the email of someone who has already signed in; email invitations
  come with notifications (Sprint 5).
- The outbox table exists; its dispatcher arrives with notifications (Sprint 5).
- Home page category cards are not links until search exists (Sprint 3).

## Sprint 2: Supply — next

Onboarding, verification, catalog, storefront. Acceptance: publish a verified provider.
Before starting, re-run the Sprint 1 checks in the README ("Check everything").

## Sprints 3-7 — not started

3 Discovery, 4 Transactions, 5 Requests, 6 Operations, 7 Pilot.

## Open decisions (founder)

Brand, whether and when to move sign-in to Okta, hosting domains (placeholders `marketplace.example` are in
the Staging and Production settings), commission, refund rules, tax responsibility,
payment capture timing, verification vendor, utility partners.
