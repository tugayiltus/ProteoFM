#!/usr/bin/env bash
# Restores a backup of tools/backup.sh into an empty installation beside or instead of the original, and starts it.
# Mail and identity traffic stay off, all sessions end and mailed one-time links stop working (ADR-0033).
#
#   tools/restore.sh <folder>                     the key ring is already in place
#   tools/restore.sh <folder> --secrets <file>    takes the key ring and the certificates from the file of the backup
#
# PROTEOFM_STATE chooses the installation, like in tools/server.sh. Its folder needs a settings.env with a
# COMPOSE_PROJECT_NAME that differs from the original. The images must be built: tools/server.sh build.
set -euo pipefail
usage() { sed -n '2,9s/^# \{0,1\}//p' "$0" >&2; exit 2; }
absolute() { case "$1" in /*) printf '%s' "${1%/}" ;; *) printf '%s' "$PWD/${1%/}" ;; esac; }

[[ $# == 1 || ($# == 3 && "$2" == --secrets) ]] || usage
[[ -n "$1" && "$1" != -* ]] || usage
source_folder="$(absolute "$1")"
secrets=""
if [[ $# == 3 ]]; then secrets="$(absolute "$3")"; fi
cd "$(dirname "${BASH_SOURCE[0]}")/.."
# shellcheck source=tools/recovery-common.sh
source tools/recovery-common.sh

umask 077
work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

# --- Checks. Up to the line "Restore" nothing is written and nothing starts.
[[ -f "$settings" ]] || fail "$settings is missing. Write the settings of the new installation first."
for file in manifest SHA256SUMS database.dump keys.tar migrations.txt counts.txt objects.txt; do
  [[ -f "$source_folder/$file" ]] || fail "Not a complete backup: $file is missing."
done
if ! (cd "$source_folder" && sums --check SHA256SUMS) > "$work/check" 2>&1; then
  grep -v ': OK$' "$work/check" >&2 || true
  fail "The backup is damaged."
fi
(cd "$source_folder" && find . -type f ! -name SHA256SUMS | LC_ALL=C sort) > "$work/present"
sed 's/^[^ ]* [ *]//' "$source_folder/SHA256SUMS" | LC_ALL=C sort > "$work/listed"
cmp -s "$work/present" "$work/listed" || fail "The backup has files that its list of checksums does not name."
while read -r size name; do
  [[ -f "$source_folder/objects/$name" && "$(wc -c < "$source_folder/objects/$name" | tr -d ' ')" == "$size" ]] \
    || fail "The backup lacks the stored file $name."
done < "$source_folder/objects.txt"
[[ "$(manifest "$source_folder" format)" == "$backup_format" ]] || fail "This version cannot read the format of the backup."

project="$(setting COMPOSE_PROJECT_NAME)"
[[ -n "$project" ]] || fail "COMPOSE_PROJECT_NAME is missing in $settings."
[[ "$project" != "$(manifest "$source_folder" project)" ]] \
  || fail "The project name $project is that of the original. Choose another COMPOSE_PROJECT_NAME in $settings."
containers="$(docker ps --all --quiet --filter "label=com.docker.compose.project=$project")"
volumes="$(docker volume ls --quiet --filter "label=com.docker.compose.project=$project")"
[[ -z "$containers$volumes" ]] || fail "The installation $project is not empty. A restore never overwrites anything."

keys="$STATE"
if [[ -n "$secrets" ]]; then
  [[ -f "$secrets" ]] || fail "$secrets is missing."
  mkdir "$work/secrets"
  tar -x -f "$secrets" -C "$work/secrets"
  keys="$work/secrets"
fi
[[ -f "$keys/key_ring" ]] || fail "The key ring is missing. Put it at $STATE/key_ring or give --secrets."
[[ "$(fingerprint "$keys" key_ring)" == "$(manifest "$source_folder" secret.key_ring)" ]] \
  || fail "The key ring is not the one of this backup. Sessions, links and stored secrets could not be opened."
if [[ -f "$STATE/key_ring" ]] && ! cmp -s "$STATE/key_ring" "$keys/key_ring"; then
  fail "$STATE/key_ring is another key ring. A restore never overwrites anything."
fi

for image in api worker migrator images gateway; do
  docker image inspect "proteofm/$image" > /dev/null 2>&1 || fail "The image proteofm/$image is missing. Run: tools/server.sh build"
done
database_image="$(sed -n 's/^ *image: \(postgres:.*\)$/\1/p' deploy/compose.yaml)"
server_version="$(docker run --rm --network none --entrypoint postgres "$database_image" --version | sed 's/.* \([0-9][0-9]*\)\..*/\1/')"
backup_version="$(manifest "$source_folder" postgresql)"
[[ "$server_version" -ge "${backup_version%%.*}" ]] \
  || fail "The backup comes from PostgreSQL $backup_version. This installation has the older version $server_version."
docker run --rm --network none proteofm/migrator migrations | LC_ALL=C sort > "$work/known"
unknown="$(LC_ALL=C sort "$source_folder/migrations.txt" | LC_ALL=C comm -23 - "$work/known")"
[[ -z "$unknown" ]] || fail "The backup comes from a newer version. This one does not know: $(xargs <<< "$unknown")"

echo "Restore of $(manifest "$source_folder" project), state of $(manifest "$source_folder" created_at), into $project"
created=1
finish() {
  local result=$?
  trap - EXIT
  rm -rf "$work"
  if [[ "$result" != 0 && "$created" == 1 ]]; then
    # The installation was empty before, so everything in it comes from this run.
    compose down --volumes --remove-orphans > /dev/null 2>&1 || true
    echo "The restore failed and was removed. The backup is unchanged." >&2
  fi
  exit "$result"
}
trap finish EXIT
trap 'exit 130' INT
trap 'exit 143' TERM

if [[ -n "$secrets" ]]; then
  mkdir -p "$STATE/certificates"
  if [[ ! -f "$STATE/key_ring" ]]; then
    cp "$keys/key_ring" "$STATE/key_ring.new"
    chmod 444 "$STATE/key_ring.new"
    mv "$STATE/key_ring.new" "$STATE/key_ring"
  fi
  if ! compgen -G "$STATE/certificates/*.pem" > /dev/null; then
    for file in "$keys"/certificates/*.pem; do
      if [[ -f "$file" ]]; then
        cp "$file" "$STATE/certificates/"
        chmod 444 "$STATE/certificates/$(basename "$file")"
      fi
    done
  fi
fi
tools/server.sh setup
tools/server.sh prepare-restore

echo "Database"
compose exec -T database pg_restore --username postgres --dbname proteofm --exit-on-error --single-transaction \
  < "$source_folder/database.dump"
sql --command "$row_counts" > "$work/counts"
diff "$source_folder/counts.txt" "$work/counts" >&2 || fail "The restored tables have other numbers of rows."

echo "Stored files: $(manifest "$source_folder" stored_files)"
if [[ -s "$source_folder/objects.txt" ]]; then
  awk '{ printf "upload-file = \"/objects/%s\"\nurl = \"http://storage:8333/proteofm/%s\"\n", $2, $2 }' \
    "$source_folder/objects.txt" | storage_transfers "$source_folder/objects" ro \
    || fail "A stored file could not be written."
fi

echo "Key files"
compose run --rm --no-deps --no-TTY --entrypoint tar api -x -o -f - -C /keys < "$source_folder/keys.tar"

# An older backup goes forward to this version. Then nothing of the original opens the copy: a session that ended
# there, or a link that was used there, would still be good here.
tools/server.sh migrator migrate
tools/server.sh migrator end-sessions --all
tools/server.sh migrator invalidate-links --all
tools/server.sh restart
created=0

echo "Mail and identity providers are off. Turn them on when this installation takes over: tools/server.sh outbound on"
