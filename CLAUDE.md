# Local Service Marketplace

- Use the .NET 10 SDK only: `source scripts/dev-env.sh` (SDK lives in `~/.dotnet`).
- Follow `docs/architecture/layering.md`: Managers, BusinessObjects, DataObjects,
  DataAccess, Contracts, Endpoints, ExternalServices, Configuration per module; everything
  wired by dependency injection.
- Configuration: `AddValidatedOptions` only; set every value for every environment. The
  build fails otherwise. Web: `config/env.schema.json` + `env()`.
- Do not hardcode categories, pricing models or provider types; they are data.
- Ports: web 3100, API 5180, SQL 14333 (3000/5080/1433 belong to another project).
- Next.js 16 differs from older versions: read `apps/web/node_modules/next/dist/docs/`
  before writing web code.
- Work sprint by sprint (blueprint section 20); verify the previous sprint's acceptance
  criteria first and keep `docs/PROGRESS.md`, ADRs and tests current.
- Seed data is fictional; partner integrations stay behind interfaces with sandbox adapters.
