# ADR 0006: Prices are rules stored as data, evaluated by one engine

Status: accepted (2026-11-30)

## Decision
- A provider's price for a service is a `PriceRules` document: base amount, optional
  minimum, adjustments tied to the category's input fields (per unit, per chosen option,
  yes/no surcharge) and optional add-ons. Amounts are integer minor units in the
  marketplace currency (`Pricing:Currency`).
- One evaluator in the Pricing module prices every model that can be computed up front
  (fixed, calculated, hourly). Models flagged `RequiresQuote` (quote, subscription) carry
  no rules. Adding a category or pricing model therefore needs data, not pricing code.
- Evaluation order is fixed and documented: base, adjustments in listed order, add-ons,
  then the minimum charge. Totals never go below zero. Discounts, mandatory fees and tax
  join this order with quotes in Sprint 3.
- Rules are validated against the category's schema version when saved: fields must
  exist and match the adjustment kind; choices must exist.
- Prices are immutable versions (`catalog.ServicePriceVersions`). Editing a price adds a
  version; a service points at its current one. Quotes and bookings will reference the
  version they used, so a completed price can always be explained and never changes.
- The provider's price preview, the storefront's "from" price and (later) quotes and
  checkout all call the same `IPricingManager`.

## Consequences
- A service keeps the schema version it was written against. When an admin publishes a
  new schema version for a category, existing services keep working on the old one;
  moving them forward is a later, explicit step.
- "From" prices are the cheapest valid scope (minimum field values, cheapest choices),
  which may be lower than a typical job. The storefront labels them "from".
