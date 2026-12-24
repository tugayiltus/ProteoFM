#!/usr/bin/env bash
# Checks formatting and shell scripts. Changes nothing. Needs restored packages and shellcheck.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

shellcheck tools/*.sh deploy/postgres/*.sh
dotnet format ProteoFM.slnx --verify-no-changes --no-restore
