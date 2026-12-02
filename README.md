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
| Tests | xUnit, WebApplicationFactory, Testcontainers, Vitest, Playwright + axe |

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

Open http://localhost:3100 and choose **Sign in**. Create your own account, or pick one
of the fictional sample accounts listed on the page (customer, provider owner, staff,
support, administrator). On first start the API applies migrations and loads the sample
data. Sign-in is handled by ASP.NET Core Identity; see `docs/adr/0004-identity-roles-and-sessions.md`
for how to switch to Okta later.

## Check everything

```bash
dotnet build      # also verifies configuration for Development, Staging and Production
dotnet test       # unit + integration (starts a throwaway SQL Server container)
npm --prefix apps/web run lint && npm --prefix apps/web run typecheck && npm --prefix apps/web test
APP_ENV=production npm --prefix apps/web run build
(cd tests/E2E && npm install && npx playwright install chromium && npx playwright test)
# beside an app that is already running:
# E2E_API_PORT=5181 E2E_WEB_PORT=3101 E2E_WEB_PRODUCTION=1 npx playwright test
```

Faster integration runs against the local SQL Server instead of a new container:

```bash
export MARKETPLACE_TEST_SQL='Server=localhost,14333;User Id=sa;Password=Local_dev_only_Passw0rd!;TrustServerCertificate=True;Encrypt=True'
```

## Common tasks

| Task | Command |
|---|---|
| Add a migration | `dotnet ef migrations add <Name> -p src/Marketplace.Infrastructure -s src/Marketplace.Api -o Persistence/Migrations` |
| Migrate and seed sample data | `scripts/seed/seed.sh --demo` |
| Regenerate the API contract and web types | `scripts/update-openapi.sh` |

## How changes reach the preview

1. Work on a branch and open a pull request into `main`; do not push to `main` directly.
2. Merge only when CI (API, web and end-to-end jobs) is green. GitHub does not enforce
   either rule yet: branch protection on a private repository needs a paid GitHub plan.
3. Merging deploys: the `deploy` job in `.github/workflows/ci.yml` runs
   `infra/azure/deploy.sh`, which builds both images, pushes them and updates the Staging
   preview in resource group `marketplace-rg`. GitHub signs in to Azure as the
   `marketplace-deploy-id` identity, which trusts only this repository's `main` branch.

The same script can be run by hand (needs `az login` and Docker). After signing up on the
site, make yourself an admin with `infra/azure/deploy.sh grant-role you@example.com Admin`.

Payments on the preview use the sandbox processor. To take test payments through Stripe
instead (ADR 0010), register the webhook endpoint the command prints in your Stripe test
dashboard and run `infra/azure/deploy.sh use-stripe`; `use-sandbox` goes back.
See [ADR 0007](docs/adr/0007-azure-preview-deployment.md).

## Where things live

```
apps/web/                      Next.js app (consumer, provider and admin areas)
src/Marketplace.Api/           host and composition root
src/Marketplace.SharedKernel/  contracts shared by all modules
src/Modules/<Module>/          one folder per business module
src/Marketplace.Infrastructure/ database context, migrations, shared adapters
tests/{Unit,Integration,E2E}/
infra/                         local Docker dependencies, Dockerfiles, Azure deploy script
docs/                          ADRs, architecture notes, progress log, API docs
```

Read `docs/architecture/layering.md` before adding code, and `docs/PROGRESS.md` for status.
