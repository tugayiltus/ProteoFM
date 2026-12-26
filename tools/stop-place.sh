# Shared by tools/backup.sh, tools/restore.sh and tools/test-recovery.sh. It is sourced, never run.
# shellcheck shell=bash
# Remembers the command that ends the script, so that the last lines of a log say where it stopped.
stopped_at=""

# Bash gives the command as it is written in the script, so a password in a variable is not in it.
remember_stop() { # <line> <command>
  local i
  stopped_at="${BASH_SOURCE[1]##*/}, line $1: ${2%%$'\n'*}"
  for ((i = 1; i < ${#FUNCNAME[@]} - 1; i++)); do
    stopped_at+=", called by ${BASH_SOURCE[i + 1]##*/}, line ${BASH_LINENO[i]}"
  done
}
tell_stop() { # <exit code>
  if [[ -n "$stopped_at" ]]; then echo "Stopped with $1 at $stopped_at" >&2; fi
}
set -E # Also inside of functions.
trap 'remember_stop "$LINENO" "$BASH_COMMAND"' ERR
