#!/usr/bin/env bash
# Usage: tools/test.sh unit|integration
# SKIP_BUILD=1 tests the output of an earlier build. tools/verify.sh uses it to build only once.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

configuration="${CONFIGURATION:-Release}"

build() {
  if [[ "${SKIP_BUILD:-0}" != 1 ]]; then
    dotnet build ProteoFM.slnx --configuration "$configuration"
  fi
}

run_project() {
  dotnet test --project "tests/$1" --configuration "$configuration" --no-build
}

case "${1:-}" in
  unit)
    build
    # Separate processes on built output: run together, fail if either fails.
    run_project ProteoFM.UnitTests &
    unit=$!
    run_project ProteoFM.ArchitectureTests &
    architecture=$!
    status=0
    wait "$unit" || status=1
    wait "$architecture" || status=1
    exit "$status"
    ;;
  integration)
    # Testcontainers reads DOCKER_HOST; colima does not use the default socket path.
    if [[ -z "${DOCKER_HOST:-}" ]]; then
      DOCKER_HOST="$(docker context inspect --format '{{.Endpoints.docker.Host}}')"
      export DOCKER_HOST
    fi
    export TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE="${TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE:-/var/run/docker.sock}"
    build
    run_project ProteoFM.IntegrationTests
    ;;
  *)
    echo "Usage: tools/test.sh unit|integration" >&2
    exit 2
    ;;
esac
