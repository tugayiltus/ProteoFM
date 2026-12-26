#!/usr/bin/env bash
# Restores a backup of tools/backup.sh into an empty installation beside or instead of the original, and starts it.
# Mail and identity traffic stay off, all sessions end and mailed one-time links stop working (ADR-0033).
#
#   tools/restore.sh <folder>                     the key ring is already in place
#   tools/restore.sh <folder> --secrets <file>    takes the key ring and the certificates from the file of the backup
#
# PROTEOFM_STATE chooses the installation, like in tools/server.sh. Its folder needs a settings.env with a
# COMPOSE_PROJECT_NAME that differs from the original. The images must be built: tools/server.sh build. That makes a new
# key ring if there is none, so put the one of the backup in place before it (docs/backup-and-restore.md).
set -euo pipefail
usage() { sed -n '2,10s/^# \{0,1\}//p' "$0" >&2; exit 2; }
absolute() { case "$1" in /*) printf '%s' "${1%/}" ;; *) printf '%s' "$PWD/${1%/}" ;; esac; }

[[ $# == 1 || ($# == 3 && "$2" == --secrets) ]] || usage
[[ -n "$1" && "$1" != -* ]] || usage
source_folder="$(absolute "$1")"
secrets=""
if [[ $# == 3 ]]; then secrets="$(absolute "$3")"; fi
cd "$(dirname "${BASH_SOURCE[0]}")/.."
# shellcheck source=tools/recovery-common.sh
source tools/recovery-common.sh
# shellcheck source=tools/stop-place.sh
source tools/stop-place.sh

umask 077
work="$(mktemp -d "${TMPDIR:-/tmp}/proteofm-restore.XXXXXX")" # Only this user can enter it.
created=0
finish() {
  local result=$?
  trap - EXIT ERR
  tell_stop "$result"
  rm -rf "$work"
  if [[ "$result" != 0 && "$created" == 1 ]]; then
    # The installation was empty before, so everything in it comes from this run.
    compose down --volumes --remove-orphans > /dev/null 2>&1 || true
    echo "The restore failed and was removed. The backup is unchanged." >&2
  fi
  exit "$result"
}
trap finish EXIT
trap 'exit 129' HUP
trap 'exit 130' INT
trap 'exit 143' TERM

# --- Checks. Up to the line "Restore of" nothing is written into the new installation and nothing starts.
[[ -f "$settings" ]] || fail "$settings is missing. Write the settings of the new installation first."
[[ -d "$source_folder" ]] || fail "$source_folder is no folder."
# Every check and every later step reads this private copy, which is still encrypted. So nobody can change a file
# between its check and its use.
only_files() { [[ -z "$(find "$1" -mindepth 1 ! -type f)" ]] || fail "The backup has links or folders that do not belong there."; }
only_files "$source_folder/"
needed="$(du -sk "$source_folder/" | awk '{ print $1 + 1024 }')"
free="$(df -Pk "$work" | awk 'NR == 2 { print $4 }')"
[[ "$free" -ge "$needed" ]] \
  || fail "The private copy of the backup needs $needed KB, but $work has $free KB. Set TMPDIR to a folder with more space."
mkdir "$work/backup"
cp -R -P "$source_folder/." "$work/backup/"
source_folder="$work/backup"
only_files "$source_folder"
check_complete "$source_folder"

if [[ -n "$secrets" ]]; then
  [[ -f "$secrets" ]] || fail "$secrets is missing."
  ring_text="$(tar -x -O -f "$secrets" key_ring 2> /dev/null)" || fail "$secrets has no key ring."
  [[ -n "$ring_text" ]] || fail "$secrets has no key ring."
  if [[ -f "$STATE/key_ring" ]] && ! ring | cmp -s - "$STATE/key_ring"; then
    fail "$STATE/key_ring is another key ring, maybe a new one of tools/server.sh build. A restore never overwrites anything."
  fi
fi
[[ -n "$ring_text" || -f "$STATE/key_ring" ]] || fail "The key ring is missing. Put it at $STATE/key_ring or give --secrets."
[[ "$(fingerprint key_ring)" == "$(manifest "$source_folder" secret.key_ring)" ]] \
  || fail "The key ring is not the one of this backup. It belongs to another installation."
# First the origin, then every file. Nothing of the backup is opened or trusted before that. The public key is no secret.
public_key > "$work/public_key"
signature -verify "$work/public_key" -signature "$source_folder/SHA256SUMS.sig" "$source_folder/SHA256SUMS" \
  > /dev/null 2>&1 || fail "The signature of the backup is wrong. Somebody changed it, or it comes from elsewhere."
listed_files "$source_folder" > "$work/present"
sed 's/^[^ ]* [ *]//' "$source_folder/SHA256SUMS" | LC_ALL=C sort > "$work/listed"
cmp -s "$work/present" "$work/listed" || fail "The backup lacks files, or has files that its signed list does not name."
if ! (cd "$source_folder" && "${sum_command[@]}" --check SHA256SUMS) > "$work/check" 2>&1; then
  grep -v ': OK$' "$work/check" >&2 || true
  fail "The backup is damaged."
fi
[[ "$(manifest "$source_folder" format)" == "$backup_format" ]] || fail "This version cannot read the format of the backup."
open_data_key "$source_folder"
check_key_files "$source_folder"

project="$(setting COMPOSE_PROJECT_NAME)"
[[ -n "$project" ]] || fail "COMPOSE_PROJECT_NAME is missing in $settings."
[[ "$project" != "$(manifest "$source_folder" project)" ]] \
  || fail "The project name $project is that of the original. Choose another COMPOSE_PROJECT_NAME in $settings."
containers="$(docker ps --all --quiet --filter "label=com.docker.compose.project=$project")"
volumes="$(docker volume ls --quiet --filter "label=com.docker.compose.project=$project")"
[[ -z "$containers$volumes" ]] || fail "The installation $project is not empty. A restore never overwrites anything."

for image in api worker migrator images gateway; do
  docker image inspect "proteofm/$image" > /dev/null 2>&1 || fail "The image proteofm/$image is missing. Put the key ring at $STATE/key_ring, then run: tools/server.sh build"
done
database_image="$(sed -n 's/^ *image: \(postgres:.*\)$/\1/p' deploy/compose.yaml)"
server_version="$(docker run --rm --network none --entrypoint postgres "$database_image" --version | sed 's/.* \([0-9][0-9]*\)\..*/\1/')"
backup_version="$(manifest "$source_folder" postgresql)"
[[ "$server_version" -ge "${backup_version%%.*}" ]] \
  || fail "The backup comes from PostgreSQL $backup_version. This installation has the older version $server_version."
docker run --rm --network none proteofm/migrator migrations | LC_ALL=C sort > "$work/known"
unknown="$(unseal "$source_folder" migrations.txt | LC_ALL=C sort | LC_ALL=C comm -23 - "$work/known")"
[[ -z "$unknown" ]] || fail "The backup comes from a newer version. This one does not know: $(printf '%s' "$unknown" | tr '\n' ' ')"

echo "Restore of $(manifest "$source_folder" project), state of $(manifest "$source_folder" created_at), into $project"
created=1

if [[ -n "$secrets" ]]; then
  mkdir -p "$STATE/certificates"
  if [[ ! -f "$STATE/key_ring" ]]; then
    ring > "$STATE/key_ring.new"
    chmod 444 "$STATE/key_ring.new"
    mv "$STATE/key_ring.new" "$STATE/key_ring"
  fi
  if ! compgen -G "$STATE/certificates/*.pem" > /dev/null; then
    while read -r file; do
      tar -x -O -f "$secrets" "$file" > "$STATE/$file"
      chmod 444 "$STATE/$file"
    done < <(tar -t -f "$secrets" | grep -E '^certificates/[A-Za-z0-9_-][A-Za-z0-9._-]*\.pem$' || true)
  fi
fi
tools/server.sh setup
tools/server.sh prepare-restore

echo "Database"
# The owner of the tables is no superuser. Its rights are enough, because the archive turns row-level security on last.
unseal "$source_folder" database.dump | compose exec -T database pg_restore --username proteofm_owner --dbname proteofm \
  --exit-on-error --single-transaction
diff <(unseal "$source_folder" counts.txt) <(sql --command "$row_counts") >&2 \
  || fail "The restored tables have other numbers of rows."

echo "Stored files: $(manifest "$source_folder" stored_files)"
stored="$(unseal "$source_folder" objects | stored_objects write)" || fail "A stored file could not be written."
[[ "$stored" == "$(unseal "$source_folder" objects.txt)" ]] || fail "The backup lacks a stored file that the database names."

echo "Key files"
unseal "$source_folder" keys.tar | compose run --rm --no-deps --no-TTY --entrypoint tar api -x -o -f - -C /keys

# An older backup goes forward to this version. Then nothing of the original opens the copy: a session that ended
# there, or a link that was used there, would still be good here.
tools/server.sh migrator migrate
tools/server.sh migrator end-sessions --all
tools/server.sh migrator invalidate-links --all
tools/server.sh restart
created=0

echo "Mail and identity providers are off. Turn them on when this installation takes over: tools/server.sh outbound on"
