#!/usr/bin/env bash
# Local project dashboard: open Claude sessions with their agents, phases, cards, planned and actual results, the last checks and the state of Git.
#   tools/dashboard.sh           renders every few seconds in the background and opens the page
#   tools/dashboard.sh --render  renders once
#   tools/dashboard.sh --stop    stops the background renderer
# The renderer ends by itself when no Claude session is open in this project. macOS only.
# Input: artifacts/dashboard/status.json (kept by hand) and artifacts/checks (written by tools/verify.sh).
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

root="$PWD"
out="$root/artifacts/dashboard"
pid_file="$out/renderer.pid"
interval=5

running() { [[ -f "$pid_file" ]] && ps -p "$(cat "$pid_file")" -o command= | grep -Fq "$root/tools/dashboard.sh --loop"; }
session_open() { lsof -a -c claude -d cwd -Fn 2>/dev/null | grep -Eq "^n$root(/|\$)"; }

case "${1:-}" in
  --render)
    python3 tools/dashboard.py
    ;;
  --loop)
    while session_open; do
      python3 tools/dashboard.py || echo "Rendering failed at $(date)" >&2
      sleep "$interval"
    done
    ;;
  --stop)
    if running; then kill "$(cat "$pid_file")"; fi
    rm -f "$pid_file"
    ;;
  "")
    python3 tools/dashboard.py
    if ! running; then
      nohup "$root/tools/dashboard.sh" --loop >/dev/null 2>"$out/renderer.log" &
      echo "$!" >"$pid_file"
    fi
    open "$out/index.html"
    ;;
  *)
    echo "Usage: tools/dashboard.sh [--render|--stop]" >&2
    exit 2
    ;;
esac
