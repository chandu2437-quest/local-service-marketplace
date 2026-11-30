# ADR 0001: Modular monolith on .NET 10 and Next.js

Status: accepted (2026-11-30)

## Decision
One deployable .NET 10 API composed of modules (`IModule`), one SQL Server database with a
schema per module, and one Next.js app. Modules: Identity, Providers, Catalog now; Pricing,
Search, Requests, Bookings, Payments, Reviews, Notifications, Admin, Analytics as their
sprints arrive.

## Why
The blueprint specifies it; one developer and a pilot-scale load do not justify
distributed services. Module boundaries keep a later split possible.

## Consequences
A single EF Core context and migration history live in `Marketplace.Infrastructure`.
Modules communicate through manager interfaces, never through each other's data objects.
Microsoft packages are pinned to the 10.0.x servicing line in `Directory.Packages.props`.
