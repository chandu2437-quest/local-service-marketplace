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

## Email confirmation and two-step sign-in (added 2026-11-30)
- **Email confirmation.** Registering creates the account but does not sign anyone in. A
  6-digit code is emailed; sign-in is refused (`auth.email_not_confirmed`, only after the
  correct password, with a fresh code sent) until it is confirmed. Resend always answers
  the same, so it cannot reveal which emails are registered. Five wrong codes lock the
  account for 15 minutes, like wrong passwords. Accounts that existed before this change
  were marked confirmed by the migration.
- **Two-step sign-in** has two methods: an authenticator app (QR code or setup key) or a
  code emailed at every sign-in. Turning it on gives eight one-time recovery codes, shown
  once. Turning it off needs the password and a current code or recovery code. Either
  method satisfies the staff MFA requirement.
- **Codes** are Identity's short-lived 6-digit codes tied to the account's security stamp
  (valid for a few minutes); no token-signing keys need to be stored or rotated for them.
- **Email delivery** goes through `IEmailSender`. Only the sandbox adapter exists: it stores
  messages in `platform.SandboxEmails` instead of sending, readable through
  `GET /v1/dev/mailbox` and the web page `/dev/mailbox` in Development only. Production
  refuses to start with the sandbox adapter (`Email:Provider`), because codes would never
  arrive; a real provider must be added before launch.

## Sign-up and sign-in validation (added 2026-11-30)
- **Passwords**: 12 to 128 characters and at least 4 different characters, and not an obvious
  guess: common words dressed up with digits or symbols, keyboard and alphabet runs,
  repeated units, or the person's own name or email (`PasswordRules`).
- **Names**: required, up to 200 characters, must contain letters, no `<`, `>` or control characters.
- **Sign-up reports every problem at once**, next to its field, including an email that is
  already registered. Sign-in names an empty field instead of answering "incorrect".
- **The browser repeats the simple checks instantly** (on leaving a field and on submit),
  adds a confirm-password field and a show/hide button. The server stays the authority; the
  common-password rules live only there.
- Not done: checking passwords against known breach lists (needs an external service) and
  acceptance of terms at sign-up (waiting for the policy text).

## Not yet built
Password reset ("forgot password"), change password, changing the email address, new
recovery codes without turning two-step off and on, refresh tokens and sign-out-everywhere.
Password reset is now unblocked by the email adapter. Until refresh tokens exist an access
token is valid until it expires (60 minutes in Staging and Production).

## Consequences
- Existing accounts do not move to Okta automatically: users would be matched by email or
  imported, and their subjects re-linked. Plan that migration when the switch is decided.
- Registration still reveals whether an email is already registered ("already registered").
  Hiding that means answering every registration the same and emailing existing owners instead.
- Someone who loses their second step and all recovery codes cannot get back in without a
  database change; an identity-checked support process is needed before the pilot.
- The authenticator key is stored by Identity in `identity.AccountTokens` unencrypted, as
  the framework does by default; protect it with database encryption at rest.
- The API rate-limits per client address. Behind the web server every user shares that
  address, so before the pilot the limiter must key on the forwarded client address or
  the signed-in user.
