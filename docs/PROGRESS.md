# Implementation progress

Updated: 2026-11-30

## Project structure (before Sprint 1) — done

- .NET 10 solution: API host, shared kernel, infrastructure, Identity/Providers/Catalog modules
- Layered folders per module; dependency-injection composition root
- Typed configuration with build-time and startup verification (API and web)
- Next.js 16 app scaffold with mirrored folder layout
- Local SQL Server via Docker compose (port 14333)
- CI workflow, ADRs 0001-0003, layering guide
- Tests: 5 unit, 3 integration (configuration verifier, host startup)

## Sprint 1: Foundation — not started

Acceptance: repo, CI, auth, roles, DB migrations, seed; tenant isolation tests.

- [ ] Auth: OIDC JWT validation, sandbox issuer for local development
- [ ] Roles: guest, consumer, provider owner/staff, admin, support
- [ ] Entities and first migration: users, memberships, providers, locations, categories, service schemas, audit, outbox
- [ ] Tenant isolation in the database context, with tests
- [ ] Seed: two categories, three fictional providers
- [ ] OpenAPI document and generated TypeScript client
- [ ] Web shell: layout, navigation, sign-in, protected areas

## Sprints 2-7 — not started

2 Supply, 3 Discovery, 4 Transactions, 5 Requests, 6 Operations, 7 Pilot. Verify the
previous sprint's acceptance criteria before starting each.

## Open decisions (founder)

Brand, real identity provider, hosting domains (placeholders `marketplace.example` are in
the Staging and Production settings), commission, refund rules, tax responsibility,
payment capture timing, verification vendor, utility partners.
