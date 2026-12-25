#!/usr/bin/env bash
# The merge gate: one build, then every independent check at the same time, then the tests of the pages, and
# a complete installation in containers last.
# Logs and exit codes stay in artifacts/checks. tools/dashboard.sh shows them.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

logs="$PWD/artifacts/checks"
mkdir -p "$logs"
rm -f "$logs"/*.log "$logs"/*.exit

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

run_together \
  lint "tools/lint.sh" \
  unit "tools/test.sh unit" \
  integration "tools/test.sh integration"
# These wait for pages to appear. Next to the containers of the other checks they run into their time limits.
run_together web "tools/test.sh web"
run_together browser "tools/test.sh browser"
run_together deployment "env SKIP_BUILD=0 tools/test-deployment.sh"
# The builds and the containers above leave empty space in the disk of Docker. It says nothing about the code, so a
# failure here is only told.
tools/free-docker-disk.sh || echo "WARN the space that Docker no longer uses was not given back" >&2
exit "$status"
