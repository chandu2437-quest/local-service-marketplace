# ADR 0005: Tenant isolation is enforced in the database context

Status: accepted (2026-11-30)

## Decision
A provider is a tenant. Isolation is enforced in two independent layers.

1. **Managers** check the actor's role for the provider before doing anything
   (Owner to manage, Staff to view, platform staff as below).
2. **`MarketplaceDbContext`** enforces it again regardless of what a manager did:
   - `ITenantPrivate` rows (memberships, verification data) carry a global query filter:
     an actor only reads rows of providers they belong to.
   - `ITenantScoped` rows and the `ITenantRoot` (the provider) cannot be inserted, changed,
     deleted or moved between tenants by an actor outside the provider. The save throws
     `TenantIsolationException`, which the API returns as 403.

Exceptions: the system actor (migrations, seeding, jobs) and Admin read and write all
tenants; Support reads all tenants but cannot write. Public read models opt out of the
filter explicitly with `IgnoreQueryFilters()` and expose only public columns of active
providers.

## Why
A forgotten check in one manager must not leak or corrupt another business's data.

## Consequences
- Every new provider-owned entity implements `ITenantScoped` or `ITenantPrivate`; nothing
  else is needed for it to be protected.
- `IgnoreQueryFilters()` is a privileged operation: each use needs a comment saying why,
  and review.
- `tests/Integration/TenantIsolationTests.cs` covers both layers. With the context
  enforcement disabled, six of those tests fail (checked on 2026-11-30).
