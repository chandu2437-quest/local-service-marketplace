# ADR 0004: Identity, roles and web sessions

Status: accepted (2026-11-30); revised the same day to use ASP.NET Core Identity instead
of a sandbox-only issuer (product owner decision).

## Decision
- **The platform is its own identity provider for now**, built on ASP.NET Core Identity
  (`Auth:LocalIdentityEnabled = true`). Identity stores sign-in accounts
  (`identity.Accounts`): password hashes, lockout (5 failures, 15 minutes) and
  authenticator-app MFA. Passwords need 12+ characters; no composition rules.
- **The API issues its own access tokens** after a successful sign-in: signed JWTs with the
  claims an OIDC provider would send (`sub`, `email`, `name`, `amr`). The API validates
  every request the same way whichever provider issued the token.
- **Accounts are separate from users.** `identity.Users` is the platform's person record
  (profile, platform role) keyed by the token subject. Nothing outside the Identity module
  touches accounts.
- **Moving to Okta (or any OIDC provider) is configuration**: set
  `Auth:LocalIdentityEnabled = false` and `Auth:Authority`. The local sign-in endpoints
  disappear and tokens are validated against the provider's published keys. A startup test
  covers this switch.
- **Roles live in the database, never in token claims.** Platform role on the user: None,
  Support, Admin. Provider role per membership: Staff, Owner. Guest is unauthenticated;
  every signed-in user is a consumer and may also belong to providers. Users are created
  on first sign-in with no special access.
- **Staff MFA.** With `Auth:RequireAdminMfa` (on in Staging and Production, off in
  Development for convenience), Support and Admin powers apply only when the session was
  started with an authenticator code.
- **Actor.** Middleware between authentication and authorization resolves the token into
  `ICurrentActor` once per request. Policies, managers and the database context read it.
- **Web session.** The Next.js server keeps the access token in an encrypted (iron-session),
  httpOnly, SameSite=Lax cookie and calls the API server-side. The browser never sees the
  token. Mutations go through Server Actions, which check the request origin (CSRF).
- **Sample accounts** (fictional users sharing `Auth:DemoAccountPassword`) exist only in
  Development; startup fails if the password is set elsewhere.

## Not yet built (needs the email adapter, Sprint 5, unless Okta arrives first)
Email confirmation, password reset, change password, turning MFA off, recovery codes,
refresh tokens and sign-out-everywhere. Until then an access token is valid until it
expires (60 minutes in Staging and Production).

## Consequences
- Existing accounts do not move to Okta automatically: users would be matched by email or
  imported, and their subjects re-linked. Plan that migration when the switch is decided.
- Registration reveals whether an email is already registered. Removing that needs the
  email-confirmation flow.
- The authenticator key is stored by Identity in `identity.AccountTokens` unencrypted, as
  the framework does by default; protect it with database encryption at rest.
- The API rate-limits per client address. Behind the web server every user shares that
  address, so before the pilot the limiter must key on the forwarded client address or
  the signed-in user.
