#!/usr/bin/env bash
# Writes one consistent backup of a running installation into a new folder: database, stored files, key files and a
# manifest. People go on working; only the worker rests. The content is encrypted for the key ring of the installation
# and the list of files is signed with it (ADR-0033). Whoever has the key ring can read and forge a backup.
#
#   tools/backup.sh <folder>                     without secrets; the manifest names those a restore needs
#   tools/backup.sh <folder> --secrets <file>    also copies them, into a file that only its owner reads
#
# PROTEOFM_STATE chooses the installation, like in tools/server.sh.
set -euo pipefail
usage() { sed -n '2,9s/^# \{0,1\}//p' "$0" >&2; exit 2; }
absolute() { case "$1" in /*) printf '%s' "${1%/}" ;; *) printf '%s' "$PWD/${1%/}" ;; esac; }

[[ $# == 1 || ($# == 3 && "$2" == --secrets) ]] || usage
[[ -n "$1" && "$1" != -* ]] || usage
target="$(absolute "$1")"
secrets=""
if [[ $# == 3 ]]; then secrets="$(absolute "$3")"; fi
cd "$(dirname "${BASH_SOURCE[0]}")/.."
# shellcheck source=tools/recovery-common.sh
source tools/recovery-common.sh
# shellcheck source=tools/stop-place.sh
source tools/stop-place.sh

[[ -f "$settings" ]] || fail "No installation in $STATE."
[[ -f "$STATE/key_ring" ]] || fail "$STATE/key_ring is missing. Without it nobody can use this backup."
[[ ! -e "$target" ]] || fail "$target exists. A backup never overwrites anything."
if [[ -n "$secrets" ]]; then
  [[ ! -e "$secrets" ]] || fail "$secrets exists. A backup never overwrites anything."
  case "$secrets" in "$target"/*) fail "Keep the secrets apart from the backup, so that losing one does not open it." ;; esac
fi

umask 077
mkdir -p "$(dirname "$target")"
# An interrupted run leaves this name at the most, and nothing restores from it.
partial="$(mktemp -d "$target.partial.XXXXXX")"
work="$(mktemp -d)"
workers=()
holder=""
secrets_partial=""

start_worker() {
  if [[ ${#workers[@]} -gt 0 ]]; then
    docker start "${workers[@]}" > /dev/null
    workers=()
  fi
}
finish() {
  local result=$?
  trap - EXIT ERR
  tell_stop "$result"
  exec 7>&-
  if [[ -n "$holder" ]]; then wait "$holder" 2> /dev/null || true; fi
  start_worker || { echo "The worker does not run. Start it: tools/server.sh restart" >&2; result=1; }
  rm -rf "$work" "$partial"
  if [[ -n "$secrets_partial" ]]; then rm -f "$secrets_partial"; fi
  exit "$result"
}
trap finish EXIT
trap 'exit 129' HUP
trap 'exit 130' INT
trap 'exit 141' PIPE
trap 'exit 143' TERM

# Only the worker deletes stored files. While it rests, every file that the snapshot names stays where it is. The API
# stores a file before it writes the row, so the snapshot names no file that is still on its way.
running="$(compose ps --quiet worker)"
while read -r id; do
  if [[ -n "$id" ]]; then workers+=("$id"); fi
done <<< "$running"
paused_at="$(date +%s)"
if [[ ${#workers[@]} -gt 0 ]]; then docker stop -t 30 "${workers[@]}" > /dev/null; fi

# Taken before the snapshot: everything that was confirmed until then is in the backup.
created_at="$(date -u +%Y-%m-%dT%H:%M:%SZ)"
# This session holds the snapshot open for the reads below. The pipe behind the query makes psql write at once.
mkfifo "$work/commands"
compose exec -T database psql --no-psqlrc --set ON_ERROR_STOP=1 --quiet --no-align --tuples-only --username postgres \
  --dbname proteofm < "$work/commands" > "$work/snapshot" &
holder=$!
exec 7> "$work/commands"
printf '%s\n' "SET idle_in_transaction_session_timeout = 0;" "BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY;" \
  "SELECT pg_export_snapshot() \\g |cat" >&7
for ((i = 0; i < 60; i++)); do
  if [[ -s "$work/snapshot" ]]; then break; fi
  sleep 0.5
done
snapshot="$(tr -d '[:space:]' < "$work/snapshot")"
[[ "$snapshot" =~ ^[0-9A-F-]+$ ]] || fail "The database gave no snapshot."
in_snapshot() {
  sql --command "BEGIN ISOLATION LEVEL REPEATABLE READ READ ONLY" --command "SET TRANSACTION SNAPSHOT '$snapshot'" \
    --command "$1" --command COMMIT
}

# From here on nothing reaches the disk without encryption.
new_data_key "$partial"
echo "Database"
compose exec -T database pg_dump --username postgres --dbname proteofm --format custom --snapshot "$snapshot" \
  < /dev/null | seal > "$partial/database.dump.enc"
in_snapshot "$row_counts" | seal > "$partial/counts.txt.enc"
migrations="$(in_snapshot 'SELECT migration_id FROM migrations.schema_migrations ORDER BY migration_id COLLATE "C"')"
[[ -n "$migrations" ]] || fail "The database is empty."
printf '%s\n' "$migrations" | seal > "$partial/migrations.txt.enc"
objects="$(in_snapshot "SELECT size || ' ' || tenant_id || '/' || id FROM org.files UNION ALL
  SELECT preview_size || ' ' || tenant_id || '/' || id || '-thumbnail' FROM org.files WHERE preview_size IS NOT NULL
  ORDER BY 1")"
printf '%s' "$objects" | seal > "$partial/objects.txt.enc"
exec 7>&-
wait "$holder"
holder=""

stored="$(printf '%s' "$objects" | grep -c '' || true)"
echo "Stored files: $stored"
if [[ "$stored" == 0 ]]; then
  seal < /dev/null > "$partial/objects.enc"
else
  printf '%s\n' "$objects" | stored_objects read | seal > "$partial/objects.enc" \
    || fail "A stored file could not be read. There is no backup."
fi

start_worker
paused_for=$(($(date +%s) - paused_at))

# Key files are only ever added. Copied after the snapshot, they open everything in it.
# Read inside the running API: Docker would write what a container of its own prints into a log on the disk.
echo "Key files"
compose exec -T api sh -c 'cd /keys && exec tar -c -f - *.xml' < /dev/null \
  | seal > "$partial/keys.tar.enc"
check_key_files "$partial"

{
  echo "format=$backup_format"
  echo "created_at=$created_at"
  echo "project=$(setting COMPOSE_PROJECT_NAME)"
  echo "application=$(git describe --always --dirty 2> /dev/null || echo unknown)"
  echo "postgresql=$(sql --command "SHOW server_version" | cut -d ' ' -f 1)"
  echo "last_migration=${migrations##*$'\n'}"
  echo "stored_files=$stored"
  echo "worker_paused_seconds=$paused_for"
  echo "# Secrets of the source. key_ring is required for a restore. Compare the others with the settings of the copy."
  echo "secret.key_ring=$(fingerprint key_ring)"
  echo "secret.settings.env=$(fingerprint settings.env)"
  for file in "$STATE"/certificates/*.pem; do
    if [[ -f "$file" ]]; then
      echo "secret.certificates/$(basename "$file")=$(fingerprint "certificates/$(basename "$file")")"
    fi
  done
  echo "# The passwords of the database and the storage, and the certificate of the storage, are made new."
} > "$partial/manifest"

if [[ -n "$secrets" ]]; then
  mkdir -p "$(dirname "$secrets")"
  secrets_partial="$(mktemp "$secrets.partial.XXXXXX")"
  COPYFILE_DISABLE=1 tar -c -f "$secrets_partial" -C "$STATE" key_ring settings.env certificates
fi

sign_files "$partial"
sync

[[ ! -e "$target" && (-z "$secrets" || ! -e "$secrets") ]] || fail "The target appeared meanwhile. There is no backup."
if [[ -n "$secrets" ]]; then
  mv "$secrets_partial" "$secrets"
  secrets_partial=""
fi
mv "$partial" "$target"
echo "Backup: $target (state of $created_at, the worker rested for $paused_for s)"
if [[ -n "$secrets" ]]; then
  echo "Secrets: $secrets. Whoever has this file can read and forge every backup. Keep it apart from them."
else
  echo "Keep $STATE/key_ring in another safe place, apart from the backup. Without it nobody can open the backup, and"
  echo "whoever has it can read and forge every backup."
fi
