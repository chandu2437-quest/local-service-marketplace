# ADR 0003: Configuration is typed, explicit per environment and verified at build

Status: accepted (2026-11-30)

## Decision
Settings and feature flags are strongly typed options registered with
`AddValidatedOptions`. The API build runs `verify-config` over Development, Staging and
Production and fails on any missing, invalid or wrongly committed value. Secrets and
per-deployment values are marked `[SuppliedAtDeploy]`, kept out of the repository and
enforced at startup. The web app applies the same model through `env.schema.json` and
`verify:env`.

## Why
A missing setting should stop the build, not surface in an environment after deploy.

## Consequences
Adding a setting or flag means stating its value for every environment in the same
change. Deploy-supplied values cannot be checked at build time; the release pipeline must
supply them and the host refuses to start without them.
