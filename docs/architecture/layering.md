# Layering and folder conventions

Every module under `src/Modules/<Module>/` uses the same folders. Dependencies point
downward only.

| Folder | Holds | May depend on |
|---|---|---|
| `Endpoints/` | HTTP route mapping. Translates contracts to manager calls. No logic. | Contracts, Managers |
| `Contracts/` | Request and response shapes of the public API. | nothing |
| `Managers/` | Use cases and orchestration: authorization, transactions, calling data access and external services. One interface plus implementation per manager. | BusinessObjects, DataAccess, ExternalServices, Configuration |
| `BusinessObjects/` | Domain models and rules (pricing maths, state transitions, validation). Pure C#: no EF Core, no HTTP. | nothing |
| `DataObjects/` | Persisted entities and their EF Core mappings. | nothing |
| `DataAccess/` | Queries and persistence against `IMarketplaceDb`. Maps data objects to business objects. | DataObjects, BusinessObjects |
| `ExternalServices/` | Interfaces for outside systems (payments, maps, email/SMS) with a sandbox adapter each. | Configuration |
| `Configuration/` | Strongly typed options for this module. | nothing |
| `<Module>Module.cs` | Registers everything above in dependency injection. | all |

The web app mirrors this under `apps/web/src/`: `app/` (routes), `components/`,
`managers/`, `business-objects/`, `data-objects/`, `external-services/`, `config/`, `lib/`.

## Rules

1. **Dependency injection for every connection.** Managers, data access, external
   services, the database, the clock and feature flags are constructor-injected. No
   `new` for services and no static service access. Each module registers its own
   services in `<Module>Module.AddServices`; the API's `Program.cs` is the only
   composition root.
2. **Modules do not reach into each other.** A module uses another module only through
   that module's manager interfaces. Cross-module database relationships are declared in
   `Marketplace.Infrastructure`.
3. **Configuration is typed and validated.** Never read `IConfiguration` or `process.env`
   directly. See below.
4. **Nothing category-specific in code.** Categories, input schemas, pricing models and
   provider capabilities are data.

## Configuration and feature flags

### API

- Declare an options class in a `Configuration/` folder and register it with
  `services.AddValidatedOptions<TOptions>("Section")`. Inject `IOptions<TOptions>`.
- Feature flags are properties on `FeatureFlagsOptions`.
- Every property must be set explicitly in every environment's `appsettings.{Env}.json`
  (or the shared `appsettings.json`). Mark a property `[OptionalSetting]` to allow omission.
- Mark secrets and per-deployment values `[SuppliedAtDeploy]`. They must not be committed
  (Development excepted) and come from environment variables, e.g.
  `Database__ConnectionString`.
- Required environments are listed in `Marketplace.Api.csproj` (`RequiredEnvironments`).

Enforcement:

| When | What fails |
|---|---|
| `dotnet build` | A required environment misses a setting, has an invalid value, lacks its file, or commits a deploy-supplied value (error `CFG001`). |
| API startup | A deploy-supplied value is absent or any value is invalid. The host does not start. |

### Web

- Declare variables in `apps/web/config/env.schema.json`; put non-secret values in
  `apps/web/config/environments/{development,staging,production}.env`.
- Read them only through `env()` from `src/config/env.ts`.
- `APP_ENV` selects the file. `npm run dev|build|lint` first runs `verify:env`, which
  fails on missing, invalid, undeclared or wrongly committed values. The server refuses
  to serve when a deploy-supplied value is missing.
