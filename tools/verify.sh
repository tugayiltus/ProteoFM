#!/usr/bin/env bash
# The merge gate: one build, then every independent check at the same time.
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

names=(lint unit integration)
commands=("tools/lint.sh" "tools/test.sh unit" "tools/test.sh integration")
pids=()
for index in "${!names[@]}"; do
  read -r -a command <<<"${commands[$index]}"
  (
    code=0
    "${command[@]}" >"$logs/${names[$index]}.log" 2>&1 || code=$?
    echo "$code" >"$logs/${names[$index]}.exit"
    exit "$code"
  ) &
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
exit "$status"
