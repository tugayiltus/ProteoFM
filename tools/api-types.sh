#!/usr/bin/env bash
# Writes the OpenAPI document of the API and the TypeScript types of the web app. Run it after a change of the API.
set -euo pipefail
cd "$(dirname "$0")/.."
PROTEOFM_WRITE_GENERATED=1 tools/test.sh only ApiContractTests
cd web
npx openapi-typescript src/api/openapi.json --output src/api/schema.d.ts
