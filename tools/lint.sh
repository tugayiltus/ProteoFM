#!/usr/bin/env bash
# Checks formatting, types, names, shell scripts and known package faults. Changes nothing. Needs restored packages and shellcheck.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

shellcheck tools/*.sh deploy/postgres/*.sh

# Independent checks: run together, fail if any fails.
pids=()
dotnet format ProteoFM.slnx --verify-no-changes --no-restore &
pids+=("$!")
node tools/naming-scan.mjs &
pids+=("$!")
npm --prefix web run typecheck &
pids+=("$!")
npm --prefix web run lint &
pids+=("$!")
npm --prefix web audit --audit-level=low &
pids+=("$!")
status=0
for pid in "${pids[@]}"; do wait "$pid" || status=1; done
exit "$status"
