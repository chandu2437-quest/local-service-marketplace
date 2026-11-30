#!/usr/bin/env bash
# Regenerates docs/api/openapi.json from the API and the TypeScript types the web app uses.
# Needs Docker (a throwaway SQL Server) or MARKETPLACE_TEST_SQL pointing at a running one.
set -euo pipefail
cd "$(dirname "$0")/.."
source scripts/dev-env.sh
UPDATE_OPENAPI=1 dotnet test tests/Integration --filter "FullyQualifiedName~OpenApiDocumentTests"
npm --prefix apps/web run generate:api
