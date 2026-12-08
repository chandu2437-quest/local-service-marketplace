# Scoutzo Services (local service marketplace)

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
- Tenant data: implement `ITenantScoped` (public read) or `ITenantPrivate` (private) on every
  provider-owned entity; justify every `IgnoreQueryFilters()` in a comment (ADR 0005).
- Managers report expected failures by throwing `Errors.*` (`MarketplaceException`).
- After changing endpoints or contracts run `scripts/update-openapi.sh`.
- Next.js keeps previous pages mounted but hidden; in Playwright use role queries, not `getByText`.
- Sign-in: ASP.NET Core Identity inside the Identity module only (`Auth:LocalIdentityEnabled`).
  Keep `Account` (credentials) separate from `User` so Okta can replace it (ADR 0004).
- End-to-end tests must not fail sign-in repeatedly on shared sample accounts (lockout).
- Prices: `PriceRules` data evaluated only by `IPricingManager`; never compute a price anywhere
  else, and never edit a price version in place (ADR 0006).
- Consumer-facing totals come from `IServiceOfferManager` (search, compare, price page, quotes) so one
  scope always gives one total; quotes are immutable snapshots (ADR 0008).
- Anything that takes or frees a provider's time runs inside a transaction holding
  `IBookingStore.LockProviderAsync`; bookings are confirmed only by verified processor events;
  never log or return a service address to a provider before confirmation (ADR 0009).
- Payment processors live behind `IPaymentProcessor` (sandbox, Stripe: ADR 0010). Test the Stripe
  adapter with `FakeStripe`, never the real API; never log Stripe's messages or request bodies.
- Requests and offers (ADR 0011): a provider sees only requests it was invited to and never who asked;
  one accepted offer per request (unique index); an accepted offer is booked through its quote.
- Operations (ADR 0012): every refund goes through `PaymentRefunds` under `IPaymentStore.LockPaymentAsync`;
  staff refunds through `IRefundManager` (reason required, second admin above the threshold). Support
  handles cases, only admins move money or settle bookings. Audit every staff action with `IAuditLog`;
  never put what people wrote (case texts) or contact details in audit data, events or emails.
- Reviews and deals (ADR 0013): a review needs a completed booking and is never edited (admins hide, with a
  reason); a deal is a discount line added by `IPricingManager`, never a changed price rule. Figures
  (`IReportManager`) are computed from bookings and the ledger, not stored.
- Outside listings (ADR 0014): businesses that have not joined come only from `IOutsideListingSource`, fetched
  on demand; never store, log or audit their details (only the source's identifier may be kept), always
  show them apart from our providers with the source credited.
- Contract type names (`*Request`, `*Response`) must be unique across modules: the OpenAPI document merges same names.
- Side effects after a change (emails, follow-up work) go through `IOutbox` and an `IOutboxHandler`;
  handlers must tolerate seeing an event twice. Event payloads never carry addresses or contact details.
- Cross-module calls go through small read-only contracts in `SharedKernel/ModuleContracts`;
  keep their implementations free of other modules' contracts to avoid dependency cycles.
- Never commit to `main`: work on a branch and open a pull request. The founder merges; never merge
  or deploy yourself, even when CI is green. Merging deploys the Staging preview automatically
  (`deploy` job, `infra/azure/deploy.sh`, ADR 0007).
- Before building a sprint or a larger piece, write a short plan and wait for the founder's OK.
  One feature per pull request; stop after each.
  Never print or commit secrets.
- Email goes through `IEmailSender` only; the sandbox adapter stores messages (read them at
  `/dev/mailbox` or `GET /v1/dev/mailbox?to=` in Development). Never log codes or addresses.
- Next.js streams page content after the static shell: in Playwright, wait for the content
  (for example `toHaveCount`) before reading it, and scope fields with `formWith(page, button)`.
