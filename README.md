# Local Service Marketplace

Local-first, two-sided service marketplace (working title). Built from
`Local_Service_Marketplace_Blueprint.docx`. All data and integrations are fictional or
sandboxed until real providers and partners are onboarded.

## Stack

| Layer | Technology |
|---|---|
| Web | Next.js 16 (App Router), TypeScript, Tailwind CSS 4 |
| API | .NET 10 minimal APIs, modular monolith |
| Data | EF Core 10, SQL Server 2025 |
| Tests | xUnit, WebApplicationFactory, Testcontainers |

## Prerequisites

- .NET 10 SDK (installed at `~/.dotnet`; run `source scripts/dev-env.sh`)
- Node.js 24+, npm
- Docker

## Run locally

```bash
source scripts/dev-env.sh
docker compose -f infra/docker-compose.yml up -d    # SQL Server on localhost:14333
dotnet run --project src/Marketplace.Api            # API on http://localhost:5180
npm --prefix apps/web install
npm --prefix apps/web run dev                       # Web on http://localhost:3100
```

## Check everything

```bash
dotnet build      # also verifies configuration for Development, Staging and Production
dotnet test
npm --prefix apps/web run lint && npm --prefix apps/web run typecheck
APP_ENV=production npm --prefix apps/web run build
```

## Where things live

```
apps/web/                      Next.js app (consumer, provider and admin areas)
src/Marketplace.Api/           host and composition root
src/Marketplace.SharedKernel/  contracts shared by all modules
src/Modules/<Module>/          one folder per business module
src/Marketplace.Infrastructure/ database context, migrations, shared adapters
tests/{Unit,Integration,E2E}/
infra/                         local Docker dependencies
docs/                          ADRs, architecture notes, progress log, API docs
```

Read `docs/architecture/layering.md` before adding code, and `docs/PROGRESS.md` for status.
