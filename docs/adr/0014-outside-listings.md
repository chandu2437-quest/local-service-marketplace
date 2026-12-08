# ADR 0014: Outside listings are fetched on demand and never stored

Date: 2026-12-08. Status: accepted.

## Context

Scoutzo should be useful before many businesses have joined, so search also shows businesses that
have not signed up, taken from a licensed listings service. Google's Places policies (read
2026-12-08) allow storing only the place ID indefinitely and coordinates for 30 days; names,
addresses, ratings, phone numbers and websites may not be copied into our database. Content must
be credited to "Google Maps", kept visually distinct from other content, and requested with a
field mask limited to what the page shows. Ratings, phone and website fall in the most expensive
request tier. The policy does not say whether showing this content beside our own listings
without a map is allowed; that needs the founder's decision (and possibly counsel) before a real
source is switched on.

## Decision

- `IOutsideListingSource` (Discovery/ExternalServices) is the only way outside businesses enter
  the system. `IDiscoveryManager.ListOutsideAsync` calls it at request time and returns the
  result; nothing is written to the database, the outbox, the audit log or logs.
- The source is chosen by `Discovery:OutsideListingsProvider`: `None` (Production) or `Sandbox`
  (Development, Staging). The sandbox source invents labelled sample businesses with reserved
  phone numbers and `.example` websites. A Google adapter is a later, separate change.
- `GET /v1/listings/outside?category=&location=` is separate from service search, so our own
  results never wait for, or fail because of, the outside source. Failures give an empty list.
- The web shows them in their own bordered section below our results, with "Not yet on Scoutzo
  Services", the source named, a note that we have not checked them, and no compare or book
  controls. Only http(s) links from a source are shown.

## Consequences

- No ratings or reviews from an outside source are mixed into our own ratings.
- Every page view with a real source costs a request; a short-lived cache needs a policy check first.
- "Claim your business" will link an outside business to a provider by the source's identifier,
  which is the one value we may keep.
