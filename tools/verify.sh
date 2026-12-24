#!/usr/bin/env bash
# The merge gate: one build, then every independent check at the same time.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

logs="$(mktemp -d)"
trap 'rm -rf "$logs"' EXIT

tools/build.sh
export SKIP_BUILD=1

names=(lint unit integration)
commands=("tools/lint.sh" "tools/test.sh unit" "tools/test.sh integration")
pids=()
for index in "${!names[@]}"; do
  read -r -a command <<<"${commands[$index]}"
  "${command[@]}" >"$logs/${names[$index]}.log" 2>&1 &
  pids+=("$!")
done

status=0
for index in "${!names[@]}"; do
  if wait "${pids[$index]}"; then
    echo "PASS ${names[$index]}"
  else
    status=1
    echo "FAIL ${names[$index]}"
    cat "$logs/${names[$index]}.log"
  fi
done
exit "$status"
