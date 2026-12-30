#!/usr/bin/env bash
# Usage: tools/test.sh unit|names|parts|integration [<part>]|ldap|web|browser [<part>]|only <TestClass>...
# `integration` runs every class. With a number it runs one of the parts that tools/test-parts.mjs makes, on Linux only.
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
  dotnet test --project "tests/$1" --configuration "$configuration" --no-build "${@:2}"
}

# The LDAP client of macOS cannot use a private certificate authority, so these tests run in a Linux container.
# It gets the repository read-only and the Docker socket, because the tests start their own containers.
run_ldap_in_container() {
  local image=proteofm-ldap-tests root="$PWD"
  DOCKER_CLI_HINTS=false docker build --quiet --tag "$image" --file tests/ProteoFM.IntegrationTests/ldap.Dockerfile \
    tests/ProteoFM.IntegrationTests/Support
  docker run --rm --network host \
    --volume "$root:$root:ro" --volume /var/run/docker.sock:/var/run/docker.sock \
    --env TESTCONTAINERS_HOST_OVERRIDE=localhost --workdir "$root" "$image" \
    dotnet "tests/ProteoFM.IntegrationTests/bin/$configuration/net10.0/ProteoFM.IntegrationTests.dll" \
    -trait Category=Ldap "$@"
}

use_docker() {
  # Testcontainers reads DOCKER_HOST; colima does not use the default socket path.
  if [[ -z "${DOCKER_HOST:-}" ]]; then
    DOCKER_HOST="$(docker context inspect --format '{{.Endpoints.docker.Host}}')"
    export DOCKER_HOST
  fi
  export TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE="${TESTCONTAINERS_DOCKER_SOCKET_OVERRIDE:-/var/run/docker.sock}"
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
  names)
    node --test tools/naming-scan.test.mjs
    ;;
  parts)
    build
    node --test tools/test-parts.test.mjs
    node tools/test-parts.mjs check
    ;;
  integration)
    use_docker
    build
    if [[ -n "${2:-}" ]]; then
      if [[ "$(uname)" != Linux ]]; then
        echo "A part runs on Linux only. Use tools/test.sh integration." >&2
        exit 2
      fi
      list="$(node tools/test-parts.mjs arguments "$2")"
      arguments=()
      while IFS= read -r argument; do arguments+=("$argument"); done <<<"$list"
      run_project ProteoFM.IntegrationTests "${arguments[@]}"
    elif [[ "$(uname)" == Linux ]]; then
      run_project ProteoFM.IntegrationTests
    else
      run_project ProteoFM.IntegrationTests --filter-not-trait Category=Ldap &
      others=$!
      run_ldap_in_container &
      ldap=$!
      status=0
      wait "$others" || status=1
      wait "$ldap" || status=1
      exit "$status"
    fi
    ;;
  web)
    npm --prefix web test
    ;;
  browser)
    # Chromium and WebKit against a build with the trial pages. Needs: npx --prefix web playwright install chromium webkit
    # With a number it runs only that part of tools/test-parts.mjs.
    shard=""
    if (($# > 1)); then shard="$(node tools/test-parts.mjs shard "$2")"; fi
    npm --prefix web run e2e -- ${shard:+"$shard"}
    ;;
  only)
    use_docker
    build
    filters=()
    for class in "${@:2}"; do filters+=(--filter-class "ProteoFM.IntegrationTests.$class"); done
    run_project ProteoFM.IntegrationTests "${filters[@]}"
    ;;
  ldap)
    build
    run_ldap_in_container "${@:2}"
    ;;
  *)
    echo "Usage: tools/test.sh unit|names|parts|integration [<part>]|ldap|web|browser [<part>]|only <TestClass>..." >&2
    exit 2
    ;;
esac
