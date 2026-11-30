# ADR 0002: Layered folders inside each module, wired by dependency injection

Status: accepted (2026-11-30)

## Decision
Each module separates Managers, BusinessObjects, DataObjects, DataAccess, Contracts,
Endpoints, ExternalServices and Configuration into folders (see
`docs/architecture/layering.md`). All collaborators, connections, flags and settings are
constructor-injected and registered in the module's `AddServices`.

## Why
Requested by the product owner for maintainability: a predictable place for every kind
of code, and replaceable implementations (sandbox adapters today, real partners later).

## Consequences
Folders, not separate projects, enforce the layers; reviews and the layering guide guard
the dependency direction. Revisit with architecture tests if violations appear.
