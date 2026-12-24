#!/usr/bin/env bash
# Writes docs/reference/database.md and docs/reference/permissions.md. Run it after a change of the schema or the roles.
set -euo pipefail
cd "$(dirname "$0")/.."
PROTEOFM_WRITE_GENERATED=1 tools/test.sh only ReferenceTests
