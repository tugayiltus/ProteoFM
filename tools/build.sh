#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

build_server() {
  dotnet restore ProteoFM.slnx --locked-mode
  dotnet build ProteoFM.slnx --no-restore --configuration "${CONFIGURATION:-Release}"
}

# Prints the size of every file. The trial pages are for tests only, so a build that holds them is refused.
build_web() {
  npm --prefix web ci --no-audit --no-fund
  npm --prefix web run build
  if grep --recursive --quiet --fixed-strings '/trial/' web/dist; then
    echo "The production build holds the trial pages." >&2
    return 1
  fi
}

# Separate toolchains: build together, fail if either fails.
build_server &
server=$!
build_web &
web=$!
status=0
wait "$server" || status=1
wait "$web" || status=1
exit "$status"
