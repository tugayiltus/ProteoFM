#!/usr/bin/env bash
# The merge gate: one build, then every independent check at the same time, then the tests of the pages, and
# a complete installation in containers, the rehearsal of backup and restore, and two installations from nothing last.
# Usage: tools/verify.sh [code|integration|integration-<number>|web|pages|pages-<number>|deployment|recovery|clean-install]...
# Without a part it runs everything. GitHub runs each part on its own machine at the same time, and there the integration
# tests and the browser tests are split into the numbered parts of tools/test-parts.mjs.
# Logs and exit codes stay in artifacts/checks. tools/dashboard.sh shows them.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

parts=("$@")
if ((${#parts[@]} == 0)); then parts=(code integration web pages deployment recovery clean-install); fi
for part in "${parts[@]}"; do
  case "$part" in
    code | integration | integration-[1-9] | integration-[1-9][0-9] | web | pages | pages-[1-9] | deployment | recovery | clean-install) ;;
    *)
      echo "Usage: tools/verify.sh [code|integration|integration-<number>|web|pages|pages-<number>|deployment|recovery|clean-install]..." >&2
      exit 2
      ;;
  esac
done

wants() {
  local part
  for part in "${parts[@]}"; do
    if [[ "$part" == "$1" ]]; then return 0; fi
  done
  return 1
}

logs="$PWD/artifacts/checks"
mkdir -p "$logs"
rm -f "$logs"/*.log "$logs"/*.exit "$logs/measurements.txt"

# Tests that measure write their figures here. They are shown also when every check passes.
export MEASUREMENTS="$logs/measurements.txt"

status=0
tools/build.sh >"$logs/build.log" 2>&1 || status=$?
echo "$status" >"$logs/build.exit"
if ((status != 0)); then
  echo "FAIL build"
  cat "$logs/build.log"
  exit "$status"
fi
export SKIP_BUILD=1

# Runs the named checks together. Arguments: name and command, in pairs.
run_together() {
  local names=() pids=() index
  while (($# > 0)); do
    local name="$1" command
    read -r -a command <<<"$2"
    shift 2
    (
      code=0
      "${command[@]}" >"$logs/$name.log" 2>&1 || code=$?
      echo "$code" >"$logs/$name.exit"
      exit "$code"
    ) &
    names+=("$name")
    pids+=("$!")
  done

  for index in "${!names[@]}"; do
    if wait "${pids[$index]}"; then
      echo "PASS ${names[$index]}"
    else
      status=1
      echo "FAIL ${names[$index]}"
      cat "$logs/${names[$index]}.log"
    fi
  done
}

checks=()
if wants code; then
  checks+=(
    lint "tools/lint.sh"
    unit "tools/test.sh unit"
    names "tools/test.sh names"
    parts "tools/test.sh parts"
  )
fi
for part in "${parts[@]}"; do
  case "$part" in
    integration) checks+=(integration "tools/test.sh integration") ;;
    integration-*) checks+=("$part" "tools/test.sh integration ${part#integration-}") ;;
  esac
done
if ((${#checks[@]} > 0)); then run_together "${checks[@]}"; fi
if [[ -s "$MEASUREMENTS" ]]; then cat "$MEASUREMENTS"; fi
# These wait for pages to appear. Next to the containers of the other checks they run into their time limits.
if wants web; then
  run_together web "tools/test.sh web"
fi
if wants pages; then
  run_together browser "tools/test.sh browser"
fi
for part in "${parts[@]}"; do
  if [[ "$part" == pages-* ]]; then run_together "$part" "tools/test.sh browser ${part#pages-}"; fi
done
if wants deployment; then
  run_together deployment "env SKIP_BUILD=0 tools/test-deployment.sh"
fi
# Nothing goes live while a backup cannot be restored. The images of the installation test are the same.
if wants recovery; then
  if wants deployment; then images_ready=1; else images_ready=0; fi
  run_together recovery "env SKIP_BUILD=$images_ready tools/test-recovery.sh"
fi
# The part deployment checks the installation itself, so it is not checked twice more here.
if wants clean-install; then
  run_together clean-install "env WITHOUT_DEPLOYMENT_TEST=1 tools/test-clean-install.sh"
fi
# The builds and the containers above leave empty space in the disk of Docker. It says nothing about the code, so a
# failure here is only told.
tools/free-docker-disk.sh || echo "WARN the space that Docker no longer uses was not given back" >&2
exit "$status"
