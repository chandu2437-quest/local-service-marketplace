#!/usr/bin/env bash
# Applies migrations and reference data to the configured database.
# Pass --demo to also load the fictional sandbox data (never in production).
set -euo pipefail
cd "$(dirname "$0")/../.."
source scripts/dev-env.sh
dotnet run --project src/Marketplace.Api -- migrate "$@"
