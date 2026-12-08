# API documentation

- `openapi.json` is the committed contract (OpenAPI 3.1), generated from the running API.
  With the API running locally it is also served at `http://localhost:5180/openapi/v1.json`.
- `apps/web/src/data-objects/api.ts` holds the TypeScript types generated from it.
- After changing an endpoint or contract, run `scripts/update-openapi.sh` and commit both
  files. CI fails if either is out of date.

## Conventions

- JSON, camelCase, UTC ISO-8601 timestamps, enums as strings.
- Errors are RFC 9457 ProblemDetails with a stable `code` and, for validation, `errors`
  keyed by field: 401 `auth.unauthenticated`, 403 `auth.forbidden`,
  404 `resource.not_found`, 409 `resource.conflict` / `resource.stale_version`,
  422 `request.invalid`, 429 `request.rate_limited`; submitting an unfinished business
  returns 409 `provider.onboarding_incomplete` with the open steps in `errors`. Booking
  conflicts are 409 with `booking.slot_unavailable`, `booking.hold_expired`,
  `booking.quote_expired`, `booking.not_bookable` or `booking.invalid_transition`; a webhook
  with a bad signature is 400 `payment.invalid_signature`.
- Edits send the `rowVersion` last read; a stale one returns 409.
- Authentication: `Authorization: Bearer <access token>`. Sign-in failures: 401
  `auth.invalid_credentials` (deliberately the same for unknown email, wrong password,
  wrong code and lockout), 401 `auth.email_not_confirmed`, and 401 `auth.mfa_required` with
  `method` (`authenticator` or `email`).

- Money is an integer in minor units (cents) with a `currency` code.
- Search and comparison take `location` (a ZIP code or city) and `scope` (a JSON object of
  answers by field key, URL-encoded). Results page with an opaque `cursor`.

## Endpoints

| Area | Endpoints | Access |
|---|---|---|
| Catalog | `GET /v1/categories`, `/categories/{slug}`, `/pricing-models` | Public |
| Providers | `GET /v1/providers/{slug}` (also answers a former address with the current profile), `/providers/{slug}/services`, `/provider-types` | Public; active providers only |
| Discovery | `GET /v1/locations?query=`, `/search?q=`, `/services/search`, `/services/compare`, `/services/{serviceId}`; `POST /v1/services/{serviceId}/price` | Public; active providers and published services only |
| Quotes | `POST /v1/quotes`; `GET /v1/quotes/{quoteId}` | Public to create; a signed-in consumer's quote is readable by them, the provider and staff |
| Bookings | `GET /v1/services/{serviceId}/slots` | Public |
| Bookings | `POST /v1/holds`, `DELETE /v1/holds/{holdId}`; `POST /v1/bookings` (needs `Idempotency-Key`), `GET /v1/bookings`, `/bookings/{bookingId}`, `POST /bookings/{bookingId}/cancel` | Signed in; a booking is visible to its consumer, the provider's members and staff |
| Provider calendar | `GET, PUT /v1/provider/organizations/{providerId}/calendar`; `POST .../calendar/time-off`; `DELETE /v1/provider/time-off/{id}`; `GET .../bookings`; `POST /v1/provider/bookings/{bookingId}/start`, `/complete` | Member |
| Payments | `GET /v1/provider/organizations/{providerId}/payouts`, `POST .../payouts/onboarding` | Member to view, Owner to start |
| Payments | `POST /v1/webhooks/payments` (signed with `X-Payment-Signature` for the sandbox, `Stripe-Signature` for Stripe); `GET /v1/payments/bookings/{bookingId}/page` (the processor's hosted payment page, null with the sandbox); `POST /v1/payments/sandbox/bookings/{bookingId}/simulate` (sandbox processor only) | Processor; the booking's consumer |
| Requests | `POST, GET /v1/requests`; `GET /v1/requests/{requestId}`; `POST .../withdraw`; `POST /v1/offers/{offerId}/accept`, `/decline`, `/release` | Signed in; a request is visible to the consumer who made it and to staff |
| Requests | `POST /v1/requests/{requestId}/offers`; `GET /v1/provider/organizations/{providerId}/opportunities`, `/{requestId}`; `POST .../{requestId}/dismiss`; `POST /v1/provider/organizations/{providerId}/offers/{offerId}/withdraw` | Owner of an invited provider |
| Identity | `GET /v1/me` | Signed in |
| Provider portal | `GET, POST /v1/provider/organizations`; `GET, PUT /{providerId}`; `GET, POST /{providerId}/members`; `DELETE /{providerId}/members/{userId}` | Member (Owner to manage) |
| Onboarding | `GET /v1/provider/organizations/{providerId}/onboarding`; `PUT .../service-area`, `.../verification`, `.../slug`; `POST .../submit` | Owner |
| Services | `GET, POST /v1/provider/organizations/{providerId}/services`; `GET, PUT /v1/provider/services/{serviceId}`; `POST .../publish`, `.../archive`, `.../price-preview` | Member to view and preview, Owner to change |
| Admin | `GET /v1/admin/users`, `/admin/providers` (filter `status=PendingReview` for the verification queue), `/admin/providers/{providerId}` | Admin, Support |
| Admin | `POST /v1/admin/providers/{providerId}/review`, `/suspend`, `/reinstate` (reason required, audited) | Admin |
| Admin | `PUT /v1/admin/users/{userId}/platform-role`; `POST /v1/admin/categories`, `/admin/categories/{id}/schemas` | Admin |
| Reviews | `GET /v1/providers/{slug}/reviews` | Public; published reviews of active providers |
| Reviews | `POST /v1/reviews`; `GET /v1/reviews/bookings/{bookingId}` | The consumer of the booking (completed jobs only, once) |
| Outside listings | `GET /v1/listings/outside?category=&location=` | Public; businesses that have not joined, fetched on demand from the configured source, empty while switched off |
| Deals | `GET /v1/providers/{slug}/deals`, `/v1/deals?location=` | Public; only while deals are switched on |
| Deals | `GET, POST /v1/provider/organizations/{providerId}/deals`; `POST /v1/provider/deals/{dealId}/end` | Member to view, Owner to change |
| Figures | `GET /v1/provider/organizations/{providerId}/summary` | Member |
| Operations | `GET /v1/admin/reviews`, `/admin/reports/revenue` | Admin, Support |
| Operations | `POST /v1/admin/reviews/{reviewId}/hide`, `/restore` (reason required, audited) | Admin |
| Support cases | `POST, GET /v1/cases`; `GET /v1/cases/{caseId}`; `POST /v1/cases/{caseId}/messages` | Signed in; a case is visible to the person who opened it and to staff |
| Operations | `GET /v1/admin/bookings`, `/admin/bookings/{bookingId}`, `/admin/bookings/{bookingId}/payment`; `GET /v1/admin/cases`, `/admin/cases/{caseId}`; `POST /admin/cases/{caseId}/take`, `/messages`, `/resolve`; `GET /v1/admin/refunds`, `/admin/reconciliation`, `/admin/requests`, `/admin/audit`, `/admin/outbox/dead-letters`, `/admin/feature-flags` | Admin, Support |
| Operations | `POST /v1/admin/bookings/{bookingId}/refunds`, `/complete`; `POST /v1/admin/refunds/{refundId}/approve` (not by the admin who asked), `/reject`; `POST /v1/admin/reconciliation/runs`; `POST /v1/admin/outbox/dead-letters/{eventId}/retry` | Admin (reason required where money or a booking changes; audited) |
| Authentication | `POST /v1/auth/register`, `/auth/email/confirm`, `/auth/email/resend`, `/auth/sign-in` | Public, rate-limited; only while the platform is its own identity provider |
| Two-step sign-in | `GET /v1/auth/mfa`; `POST /auth/mfa/enrollment`, `/enrollment/complete` (authenticator); `POST /auth/mfa/email`, `/email/complete`, `/email/code` (emailed codes); `POST /auth/mfa/disable` | Signed in |
| Development | `GET /v1/dev/mailbox?to=` (sandbox emails) | Development only |
| Authentication | `GET /v1/auth/demo-accounts` | Development only |
