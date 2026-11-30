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
  422 `request.invalid`, 429 `request.rate_limited`.
- Edits send the `rowVersion` last read; a stale one returns 409.
- Authentication: `Authorization: Bearer <access token>`. Sign-in failures: 401
  `auth.invalid_credentials` (deliberately the same for unknown email, wrong password,
  wrong code and lockout) and 401 `auth.mfa_required`.

## Sprint 1 endpoints

| Area | Endpoints | Access |
|---|---|---|
| Catalog | `GET /v1/categories`, `/categories/{slug}`, `/pricing-models` | Public |
| Providers | `GET /v1/providers/{slug}`, `/provider-types` | Public |
| Identity | `GET /v1/me` | Signed in |
| Provider portal | `GET, POST /v1/provider/organizations`; `GET, PUT /{providerId}`; `GET, POST /{providerId}/members`; `DELETE /{providerId}/members/{userId}` | Member (Owner to manage) |
| Admin | `GET /v1/admin/users`, `/admin/providers` | Admin, Support |
| Admin | `PUT /v1/admin/users/{userId}/platform-role`; `POST /v1/admin/categories`, `/admin/categories/{id}/schemas` | Admin |
| Authentication | `POST /v1/auth/register`, `/auth/sign-in` | Public, rate-limited; only while the platform is its own identity provider |
| Authentication | `POST /v1/auth/mfa/enrollment`, `/auth/mfa/enrollment/complete` | Signed in |
| Authentication | `GET /v1/auth/demo-accounts` | Development only |
