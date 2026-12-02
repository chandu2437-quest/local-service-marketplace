# ADR 0008: Discovery combines modules; quotes are snapshots

Status: accepted (2026-12-01)

## Decision
- A **Discovery** module serves guests and consumers: location, search, comparison and
  quote endpoints. It owns no tables. It asks Providers "who works here?"
  (`IProviderLocator`), Catalog "what does this scope cost?" (`IServiceOfferManager`) and
  Pricing to freeze a result (`IQuoteManager`).
- **One scope, one total.** Search, comparison, the price page and quotes all price through
  `IServiceOfferManager`, which uses the one pricing engine. A category search validates the
  answers against the category's current schema; a service still on an older schema version
  is listed as "quote required" instead of being priced for a scope it was not written for.
- **Exact prices and quote-only listings are separate lists.** Only exact prices are
  sorted, filtered by total and paged. Add-ons belong to one provider's service, so they are
  chosen on the price page, not in a category search.
- **Location is approximate.** Visitors give a ZIP code or city (resolved by the geocoder
  adapter) and the web app remembers it in a cookie. A provider is listed when the place is
  within its service radius, checked in SQL Server with geography distance. "Nearby"
  results reach `Discovery:NearbyExtraKm` further and are marked as outside the usual area;
  such a price can be viewed but not saved as a quote.
- **A quote is an immutable snapshot** (`pricing.Quotes`): service, price version, answers
  with their labels, add-ons, lines, total, currency, place and expiry
  (`Pricing:QuoteValidMinutes`). A guest's quote is readable by whoever holds its id; a
  signed-in consumer's by them, the provider's members and platform staff. Quotes are
  created by consumers about a provider, so they are deliberately not tenant-scoped.
- Search results are computed per request and paged with an opaque cursor. Text search
  matches category names and synonyms in memory and provider names in SQL.

## Consequences
- Search prices every eligible service in memory before sorting. That is fine at pilot
  scale (tens of providers per category); a search index or precomputed prices is the next
  step if supply grows, as the blueprint anticipates.
- Rating and availability filters are not offered yet: reviews arrive in Sprint 6 and
  slots in Sprint 4. Requests for quote-only services arrive in Sprint 5.
- Tax and mandatory fees are not calculated: `taxAmount` is null on quotes and pages say tax
  is added at checkout. When they are decided they go into the pricing engine so every
  caller shows them the same way.
- Checkout (Sprint 4) must re-check a quote's expiry and the provider's availability.
