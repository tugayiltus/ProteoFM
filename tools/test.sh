#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

configuration="${CONFIGURATION:-Release}"

case "${1:-}" in
  unit)
    dotnet build ProteoFM.slnx --configuration "$configuration"
    # Separate processes on built output: run together, fail if either fails.
    dotnet test --project tests/ProteoFM.UnitTests --configuration "$configuration" --no-build &
    unit=$!
    dotnet test --project tests/ProteoFM.ArchitectureTests --configuration "$configuration" --no-build &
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
    dotnet test --project tests/ProteoFM.IntegrationTests --configuration "$configuration"
    ;;
  *)
    echo "Usage: tools/test.sh unit|integration" >&2
    exit 2
    ;;
esac
