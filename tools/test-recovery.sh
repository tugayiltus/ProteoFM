#!/usr/bin/env bash
# The rehearsal of a disaster: fills an installation, backs it up while people work, restores it into a second, empty
# one and compares both. Damaged, changed, foreign and newer backups must be refused. It also measures the search, a
# large list and the reports. Any difference ends with 1. The numbers go into artifacts/recovery-report.md.
# KEEP=1 leaves both installations running. SKIP_BUILD=1 uses the images of an earlier build.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

root="$PWD/artifacts/recovery-test"
report="$PWD/artifacts/recovery-report.md"
password="$(openssl rand -hex 16)"
source_project=proteofm-recovery-source
copy_project=proteofm-recovery-copy

# Large enough that a missing index reads many times more rows than the limit allows.
work_orders=20000
# A slow runner needs a fraction of this.
seconds_limit=3
# One work order needs a few rows. Without the index of the time entries it takes all of them.
rows_limit=2000

installation() { # source|copy
  export PROTEOFM_STATE="$root/$1"
  work="$PROTEOFM_STATE/work"
  if [[ "$1" == source ]]; then url=https://localhost:9543 mailbox=http://127.0.0.1:9125; fi
  if [[ "$1" == copy ]]; then url=https://localhost:9643 mailbox=http://127.0.0.1:9225; fi
}
installation source
# shellcheck source=tools/installation-checks.sh
source tools/installation-checks.sh
# shellcheck source=tools/stop-place.sh
source tools/stop-place.sh

write_settings() { # <project> <http> <https> <mail> <third part of the network>
  mkdir -p "$work"
  chmod 700 "$PROTEOFM_STATE"
  sed -e "s/=proteofm-v2\$/=$1/" -e "s/8080/$2/" -e "s/8443/$3/" -e "s/=8025/=$4/" -e "s/172\.30\.94\./172.30.$5./" \
    deploy/example.env > "$PROTEOFM_STATE/settings.env"
  chmod 600 "$PROTEOFM_STATE/settings.env"
}
background="" # What runs beside the script: the traffic, a backup or a restore.
events=""     # The process that listens to Docker.
remove() {
  local name
  # Only the two projects of this rehearsal, whose names are written into their own settings.
  for name in copy source; do
    installation "$name"
    if [[ -f "$PROTEOFM_STATE/settings.env" ]]; then
      compose down --volumes --remove-orphans > /dev/null 2>&1 || echo "Some containers of $name are left." >&2
    fi
  done
  rm -rf "$root"
}
finish() {
  local result=$?
  trap - EXIT ERR
  tell_stop "$result"
  touch "$root/stop"
  if [[ -n "$events" ]]; then kill "$events" 2> /dev/null || true; fi
  if [[ -n "$background" ]]; then wait "$background" || true; fi
  if [[ "${KEEP:-0}" == 1 ]]; then echo "Still running: https://localhost:9543 and https://localhost:9643 ($root)"; else remove; fi
  exit "$result"
}

value() { python3 -c 'import json,sys; print(json.load(sys.stdin)[sys.argv[1]])' "$1"; }
as() { call --cookie "$work/$1" "${@:2}"; } # <slug> <argument of curl>...
send() { # <slug> <argument of curl>... Prints the answer, or ends with it.
  local slug="$1" answer
  shift
  answer="$(as "$slug" --header "X-CSRF-TOKEN: $(< "$work/$slug.token")" --write-out '\n%{http_code}' "$@")"
  if [[ "${answer##*$'\n'}" != 2* ]]; then echo "The API answered: $answer" >&2; return 1; fi
  printf '%s' "${answer%$'\n'*}"
}
enter() { # <slug>
  check "$1 signs in" equals 204 "$(sign_in "$1" "$password" "$work/$1")"
  as "$1" --cookie-jar "$work/$1" "$url/api/v1/antiforgery" | value token > "$work/$1.token"
}
organization() { echo "$url/api/v1/orgs/$(< "$root/$1.id")"; } # <slug>
file_status() { as south --output /dev/null --write-out '%{http_code}' "$(organization south)/files/$1"; } # <file>/<part>
held() { as south "$(organization south)/files/$1/content" | grep -ao '"code":"file[^"]*"'; }              # <file>
file_sum() { as south "$(organization south)/files/$1/content" | sha256; }                                 # <file>
sha256() { openssl dgst -sha256 -r | cut -d ' ' -f 1; }
now() { python3 -c 'import time; print(time.time())'; }
since() { python3 -c 'import sys,time; print(round(time.time() - float(sys.argv[1]), 1))' "$1"; }
at_most() { python3 -c 'import sys; sys.exit(float(sys.argv[2]) > float(sys.argv[1]))' "$1" "$2" \
  || { echo "        at most $1, got $2" >&2; return 1; }; }
at_least() { [[ "$2" -ge "$1" ]] || { echo "        at least $1, got $2" >&2; return 1; }; }
note() { echo "| $1 | $2 |" >> "$report"; }
one() { # <query>. Prints its value, or ends when there is none.
  local answer
  answer="$(database "$1")"
  if [[ -z "$answer" ]]; then echo "Nothing found: $1" >&2; return 1; fi
  printf '%s' "$answer"
}

remove
trap finish EXIT
trap 'exit 130' INT
trap 'exit 143' TERM
mkdir -p "$root/private"
installation source
write_settings "$source_project" 9180 9543 9125 96
server setup
if [[ "${SKIP_BUILD:-0}" != 1 ]]; then server build > "$work/build.log" 2>&1 || { tail -30 "$work/build.log" >&2; echo "The build failed." >&2; exit 1; }; fi
server restart > "$work/start.log" 2>&1 || {
  tail -30 "$work/start.log" >&2
  compose logs --no-color --tail 25 >&2
  echo "The source did not start." >&2
  exit 1
}
server certificate > "$work/authority.crt"

echo "# Two organizations with work in progress"
for slug in north south; do
  check "$slug is made" create_tenant "$slug" "$password"
  one "select id from platform.tenants where slug = '$slug'" > "$root/$slug.id"
  enter "$slug"
  one "select id from org.work_types where tenant_id = '$(< "$root/$slug.id")' and key = 'corrective'" > "$root/$slug.type"
done
me="$(as south "$url/api/v1/me" | python3 -c 'import json,sys; print(json.load(sys.stdin)["user"]["id"])')"
south="$(organization south)"
head_office="$(one "select id from org.facilities where tenant_id = '$(< "$root/south.id")' and code = 'HQ'")"
facility="$(send south --json '{"kind":"Facility","parentId":null,"code":"DOCK","name":"Dock","timeZone":"Europe/Istanbul"}' \
  "$south/locations" | value id)"
# People get this role by invitation, for one facility. The administrator takes it at the dock, to start and deliver
# work there.
member="$(one "select membership_id from identity.role_assignments
  where tenant_id = '$(< "$root/south.id")' and role = 'OrgAdmin'")"
database "insert into identity.role_assignments (id, tenant_id, membership_id, facility_id, role, created_at)
  values (gen_random_uuid(), '$(< "$root/south.id")', '$member', '$facility', 'Technician', now())" > "$work/role"
category="$(send south --json '{"code":"PUMP","name":"Pumps"}' "$south/asset-categories" | value id)"
new_asset() { # <facility> <code>
  send south --json "{\"facilityId\":\"$1\",\"code\":\"$2\",\"name\":\"Pump $2\",\"categoryId\":\"$category\",\"criticality\":\"Low\"}" \
    "$south/assets" | value id
}
asset="$(new_asset "$facility" P1)"
other_asset="$(new_asset "$head_office" P2)"
label="$(send south --request POST "$south/assets/$asset/labels" | value code)"
send south --request POST "$south/locations/$facility/labels" > "$work/location-label"
write_samples
upload() { # <name> <content type>
  send south --header "Content-Type: $2" --data-binary "@$work/$1" "$south/assets/$asset/files?name=$1" | value id
}
harmless="$(upload harmless.pdf application/pdf)"
harmful="$(upload harmful.pdf application/pdf)"
photo="$(upload photo.png image/png)"
patience=240 check "a scanned file opens" eventually 200 file_status "$harmless/content"
check "a harmful file is refused" eventually '"code":"file.scan_refused"' held "$harmful"
check "a picture has a preview" eventually 200 file_status "$photo/thumbnail"

calendar="$(send south --json '{"name":"Always","timeZone":"Europe/Istanbul","holidays":[],"seriesId":null,"hours":[
  {"day":"Monday","fromMinute":0,"toMinute":1440},{"day":"Tuesday","fromMinute":0,"toMinute":1440},
  {"day":"Wednesday","fromMinute":0,"toMinute":1440},{"day":"Thursday","fromMinute":0,"toMinute":1440},
  {"day":"Friday","fromMinute":0,"toMinute":1440},{"day":"Saturday","fromMinute":0,"toMinute":1440},
  {"day":"Sunday","fromMinute":0,"toMinute":1440}]}' "$south/sla/calendars")"
send south --json '{"version":1}' "$south/sla/calendars/$(value id <<< "$calendar")/publish" > "$work/answer"
policy="$(send south --json "{\"facilityId\":\"$facility\",\"calendarSeriesId\":\"$(value seriesId <<< "$calendar")\",
  \"targets\":[{\"priority\":\"High\",\"responseMinutes\":6000,\"resolutionMinutes\":9000}],\"pausingReasons\":[\"Parts\"]}" \
  "$south/sla/policies" | value id)"
send south --json '{"version":1}' "$south/sla/policies/$policy/publish" > "$work/answer"

new_work() { # <slug> <facility> <priority> <title> <assignment>
  send "$1" --json "{\"facilityId\":\"$2\",\"workTypeId\":\"$(< "$root/$1.type")\",\"priority\":\"$3\",\"title\":\"$4\",
    \"description\":\"Part of the rehearsal\",\"locationId\":null,\"assetId\":null,\"categoryId\":null,\"dueAt\":null,
    \"estimateMinutes\":null,\"remindAt\":null,\"assignment\":$5}" "$(organization "$1")/work-orders"
}
started="$(new_work south "$facility" High "Replace the seal of the pump" "{\"assigneeId\":\"$member\",\"teamId\":null,\"departmentId\":null}")"
running="$(value id <<< "$started")"
send south --json "{\"version\":$(value version <<< "$started")}" "$south/work-orders/$running/start" > "$work/answer"
open="$(new_work south "$facility" High "Paint the door of the dock" null | value id)"
north_facility="$(one "select id from org.facilities where tenant_id = '$(< "$root/north.id")' and code = 'HQ'")"
north_work="$(new_work north "$north_facility" Low "Only the north reads this" null | value id)"
check "the work has an SLA period" equals 1 "$(database "select count(*) from org.sla_periods
  where work_order_id = '$running' and ended_at is null and resolution_due_at is not null")"

invite() { # <email>
  send south --json "{\"email\":\"$1\",\"grants\":[{\"role\":\"Requester\",\"facilityId\":\"$facility\"}]}" \
    "$south/invitations" > "$work/answer"
}
invite visitor@south.test
link_works="select count(*) from identity.invitations where email = 'visitor@south.test' and code_hash is not null"
check "an invitation is mailed with its link" eventually 1 database "$link_works"

echo "# $work_orders work orders in one organization"
light="Depoda ışık yanmıyor"
dark="DEPODA IŞIK YANMIYOR"
roof="ÇATI katında şişe ve yağ"
database "
  create temporary table bulk on commit preserve rows as
    select gen_random_uuid() id, n, timestamptz '2025-01-01 08:00+03' + n * interval '20 minutes' created_at
    from generate_series(1, $work_orders) n;
  insert into org.work_orders (id, tenant_id, year, sequence, is_request, status, facility_id, work_type_id, priority,
      title, description, created_by, created_at, closed_at, version)
    select id, '$(< "$root/south.id")', 2025, n, false, case when n % 10 = 0 then 'Open' else 'Closed' end, '$facility',
      '$(< "$root/south.type")', 'High',
      case when n % 100 = 1 then '$light' when n % 100 = 2 then '$dark'
        when n % 100 = 3 then '$roof' else 'Inspection ' || n end,
      'Made by the rehearsal', '$me', created_at, case when n % 10 <> 0 then created_at + interval '5 hours' end, 1
    from bulk;
  insert into org.work_order_counters (tenant_id, year, last) values ('$(< "$root/south.id")', 2025, $work_orders);
  insert into org.time_entries (id, tenant_id, work_order_id, user_id, kind, started_at, ended_at, minutes)
    select gen_random_uuid(), '$(< "$root/south.id")', id, '$me', 'Manual', created_at, created_at + interval '30 minutes', 30
    from bulk;
  insert into org.sla_periods (id, tenant_id, work_order_id, policy_id, calendar_id, started_at, is_reopened, priority,
      paused_time, escalated_level, escalation_levels, resolution_due_at, responded_at, ended_at, outcome)
    select gen_random_uuid(), tenant_id, bulk.id, policy_id, calendar_id, bulk.created_at, false, 'High', interval '0', 0,
      '[]', bulk.created_at + interval '6 days', bulk.created_at + interval '1 hour', bulk.created_at + interval '5 hours', 'Closed'
    from bulk, org.sla_periods where work_order_id = '$running' and n % 10 <> 0;" > "$work/bulk"
database "analyze" > "$work/bulk"

{
  echo "# Rehearsal of backup and restore"
  echo
  echo "Made by \`tools/test-recovery.sh\` on $(date -u +%Y-%m-%dT%H:%M:%SZ), version $(git describe --always --dirty)."
  echo
  echo "| Measurement | Result |"
  echo "| --- | --- |"
} > "$report"

# The worker would read the same tables, and the counts below belong to one request.
compose stop worker > /dev/null 2>&1
slowest() { # <address>. The worst of three answers in seconds, or 999 for a refusal.
  local i answer worst=0
  for ((i = 0; i < 3; i++)); do
    answer="$(as south --output "$work/answer" --write-out '%{http_code} %{time_total}' "$1")"
    if [[ "$answer" != "200 "* ]]; then answer="0 999"; fi
    worst="$(python3 -c 'import sys; print(max(map(float, sys.argv[1:])))' "$worst" "${answer#* }")"
  done
  echo "$worst"
}
measure() { # <name> <address>
  local seconds
  seconds="$(slowest "$2")"
  check "$1 needs at most $seconds_limit s" at_most "$seconds_limit" "$seconds"
  note "$1, worst of 3" "$seconds s"
}
search() { # <words>. Prints how many work orders it finds.
  as south --get --data-urlencode "search=$1" "$south/work-orders?facilityId=$facility" | value total
}
encoded() { python3 -c 'import sys,urllib.parse; print(urllib.parse.quote(sys.argv[1]))' "$1"; }
dotless="ışık"
period="from=2025-01-01&to=2025-12-31"
measure "First page of $work_orders work orders" "$south/work-orders?facilityId=$facility&pageSize=100"
measure "Last page of $work_orders work orders" "$south/work-orders?facilityId=$facility&pageSize=100&page=200"
measure "Report over $work_orders work orders" "$south/reports/work-orders?facilityId=$facility&$period"
measure "Dashboard over $work_orders work orders" "$south/dashboard?facilityId=$facility&$period"
measure "Turkish search in $work_orders work orders" "$south/work-orders?search=$(encoded "$dotless")"
share=$((work_orders / 100))
for words in "ışık yanmıyor" "IŞIK YANMIYOR" "depoda işik"; do
  check "a search for $words finds capital and small letters" equals $((2 * share)) "$(search "$words")"
done
for words in "çatı" "ÇATI" "şişe" "ŞİŞE" "yağ" "YAĞ"; do
  check "a search for $words finds its work" equals "$share" "$(search "$words")"
done

rows_read() { # Rows that the database takes from the time entries for one work order.
  # A connection of the API reports what it read after ten seconds without work at the latest.
  sleep 11
  database "select pg_stat_reset()" > "$work/answer"
  as south "$(organization south)/work-orders/$running/time-entries" > "$work/answer"
  sleep 11
  database "select seq_tup_read + coalesce(idx_tup_fetch, 0) from pg_stat_user_tables where relname = 'time_entries'"
}
rows="$(rows_read)"
check "the hours of one work order are read through an index" at_most "$rows_limit" "$rows"
check "the count of rows is measured" at_least 1 "$rows"
note "Rows read for the hours of one work order" "$rows"
compose start worker > /dev/null 2>&1

echo "# Waiting mail"
compose stop mail > /dev/null 2>&1
invite guest@south.test
send south --json '{"organization":"south","email":"admin@south.test"}' "$url/api/v1/auth/password/forgot" > "$work/answer"
waiting="select id from platform.outbox where processed_at is null and dead_lettered_at is null and attempts > 0 order by id"
check "two mails wait and were tried" eventually 2 database "select count(*) from ($waiting) waiting"
database "$waiting" > "$root/waiting"
mails="$(sed "s/.*/'&'/" "$root/waiting" | paste -sd , -)"

echo "# Backup while people work"
backup() { PROTEOFM_STATE="$root/source" tools/backup.sh "$@"; }
workers() { docker ps --quiet --filter "label=com.docker.compose.project=$source_project" \
  --filter label=com.docker.compose.service=worker; }
env PROTEOFM_STATE="$root/source" tools/backup.sh "$root/interrupted" > "$work/interrupted.log" 2>&1 &
background=$!
# A small backup is quick, so this looks more often than "eventually".
for ((i = 0; i < 600; i++)); do
  if compgen -G "$root/interrupted.partial.*/database.dump.enc" > /dev/null; then break; fi
  sleep 0.1
done
kill -TERM "$background"
code=0
wait "$background" || code=$?
background=""
check "an interrupted backup fails" equals 143 "$code"
check "an interrupted backup leaves nothing" equals "" "$(compgen -G "$root/interrupted*" || true)"
check "the worker runs again after it" equals 1 "$(workers | grep -c .)"

docker events --filter type=container --filter event=create --filter "label=com.docker.compose.project=$source_project" \
  --format '{{.Actor.Attributes.name}}' > "$root/created" &
events=$!
cp "$work/south.token" "$root/traffic.token"
python3 -c 'import json,sys; print(json.dumps(dict(pair.split("=", 1) for pair in sys.argv[1:])))' \
  "organization=$south" "facility=$head_office" "type=$(< "$root/south.type")" "asset=$other_asset" \
  "file=$work/harmless.pdf" "cookies=$work/south" "authority=$work/authority.crt" "form=$root/traffic.token" \
  > "$root/traffic.json"
python3 tools/recovery-traffic.py work "$root/traffic" "$root/stop" < "$root/traffic.json" &
background=$!
sleep 5
backup_start="$(now)"
backup "$root/backup" --secrets "$root/secrets.tar"
backup_seconds="$(since "$backup_start")"
sleep 5
touch "$root/stop"
check "people work during the whole backup" wait "$background"
background=""
kill "$events"
wait "$events" || true
events=""
# From here on the source stands still, so that every difference is one of the backup.
compose stop worker > /dev/null 2>&1
manifest() { sed -n "s/^$1=//p" "$root/backup/manifest"; }
created_at="$(manifest created_at)"
traffic="$(python3 tools/recovery-traffic.py summary "$root/traffic" "$created_at")"
check "nobody is refused during the backup" equals 0 "$(value refused <<< "$traffic")"
check "nobody waits long during the backup" at_most 20 "$(value gap <<< "$traffic")"
check "people worked after the moment of the backup" at_least 1 "$(value later <<< "$traffic")"
check "the backup starts no container, whose output Docker would keep on the disk" equals "" "$(< "$root/created")"
check "a finished backup is not overwritten" lacks "Backup:" "$(backup "$root/backup" 2>&1 || true)"
check "only the owner reads the secrets" equals "-rw-------" "$(find "$root/secrets.tar" -exec ls -l {} + | cut -c 1-10)"

known=("Replace the seal" "Only the north reads this" "admin@south.test" "harmless.pdf" "%PDF-1" "PGDMP" "<encryptedSecret")
logs="$(docker ps --all --quiet --filter "label=com.docker.compose.project=$source_project" \
  | while read -r id; do docker logs "$id" 2>&1; done)"
for text in "${known[@]}"; do
  found="$(grep -rlaF -- "$text" "$root/backup" || true)"
  check "nobody reads '$text' in the backup" equals "" "$found"
done
for text in "Replace the seal" "%PDF-1" "PGDMP" "<encryptedSecret"; do
  check "'$text' is in no log of a container" equals 0 "$(grep -caF -- "$text" <<< "$logs" || true)"
done
# Without this, the searches above could look for something that is nowhere.
check "the opened backup has a database" equals PGDMP "$(
  # shellcheck source=tools/recovery-common.sh
  source tools/recovery-common.sh
  open_data_key "$root/backup"
  unseal "$root/backup" database.dump 2> /dev/null | head -c 5 || true
)"

echo "# Backups that must be refused"
source_state() {
  installation source
  status --cookie "$work/south" "$url/api/v1/me"
  echo
  as south "$(organization south)/work-orders/$running"
  echo
  compose ps --services --status running | LC_ALL=C sort
  # shellcheck source=tools/recovery-common.sh
  source tools/recovery-common.sh
  sql --command "$row_counts"
}
copy_state() {
  docker ps --all --quiet --filter "label=com.docker.compose.project=$copy_project"
  docker volume ls --quiet --filter "label=com.docker.compose.project=$copy_project"
  ls "$root/private"
}
baseline="$(source_state)"
check "the source answers" equals 200 "$(head -n 1 <<< "$baseline")"
installation copy
write_settings "$copy_project" 9280 9643 9225 97
restore() { TMPDIR="$root/private" PROTEOFM_STATE="${target:-$root/copy}" tools/restore.sh "$@"; }
refuses() { # <name> <message> <argument of the restore>...
  local name="$1" message="$2" output code=0
  shift 2
  output="$(restore "$@" 2>&1)" || code=$?
  check "refused: $name" contains "$message" "$output"
  check "  with an exit code" at_least 1 "$code"
  check "  and nothing is left of it" equals "" "$(copy_state)"
  check "  and the source works unchanged" equals "$baseline" "$(source_state)"
}
variant() { rm -rf "$root/variant"; cp -R "$root/backup" "$root/variant"; }
# Changes a copy of the backup like somebody who has the key ring in $1: $2 is a function that writes new files.
forge() { (
  # shellcheck source=tools/recovery-common.sh
  source tools/recovery-common.sh
  STATE="$1"
  if [[ "$2" != true ]]; then open_data_key "$root/variant"; fi
  "$2"
  sign_files "$root/variant"
); }
without_objects() { seal < /dev/null > "$root/variant/objects.enc"; }
from_the_future() {
  { unseal "$root/variant" migrations.txt; echo 99991231235959_Later; } > "$root/list"
  seal < "$root/list" > "$root/variant/migrations.txt.enc"
}
repack_keys() { (cd "$root/keys" && COPYFILE_DISABLE=1 tar -c -f - -- *.xml) | seal > "$root/variant/keys.tar.enc"; }
unpack_keys() {
  rm -rf "$root/keys"
  mkdir "$root/keys"
  unseal "$root/variant" keys.tar | tar -x -f - -C "$root/keys"
}
foreign_key() {
  local file foreign
  unpack_keys
  foreign="$(openssl x509 -in "$root/stranger/key_ring" -outform DER | openssl base64 -A)"
  for file in "$root"/keys/key-*.xml; do
    python3 - "$file" "$foreign" << 'PYTHON'
import pathlib, re, sys
file = pathlib.Path(sys.argv[1])
text, count = re.subn(r"<X509Certificate>[^<]*", "<X509Certificate>" + sys.argv[2], file.read_text())
assert count == 1
file.write_text(text)
PYTHON
  done
  repack_keys
}
linked_key() {
  unpack_keys
  ln -s /etc/hostname "$root/keys/key-00000000-0000-0000-0000-000000000000.xml"
  repack_keys
}
other_name() {
  unpack_keys
  echo "<key/>" > "$root/keys/authorized.xml"
  repack_keys
}
secrets=(--secrets "$root/secrets.tar")
new_sums() { (cd "$root/variant" && find . -type f ! -name 'SHA256SUMS*' | LC_ALL=C sort | xargs openssl dgst -sha256 -r \
  | sed 's/ \*/  /') > "$root/sums" && mv "$root/sums" "$root/variant/SHA256SUMS"; }
change_dump() { python3 - "$root/variant/database.dump.enc" << 'PYTHON'
import pathlib, sys
file = pathlib.Path(sys.argv[1])
content = bytearray(file.read_bytes())
content[len(content) // 2] ^= 1
file.write_bytes(content)
PYTHON
}
mkdir -p "$root/stranger" "$root/no-space"
openssl req -x509 -newkey rsa:3072 -nodes -days 1 -subj "/CN=Another installation" -keyout "$root/stranger/key" \
  -out "$root/stranger/certificate" 2> /dev/null
cat "$root/stranger/key" "$root/stranger/certificate" > "$root/stranger/key_ring"
tar -c -f "$root/stranger.tar" -C "$root/stranger" key_ring

refuses "a restore without the key ring" "The key ring is missing" "$root/backup"
refuses "the key ring of another installation" "It belongs to another installation" "$root/backup" --secrets "$root/stranger.tar"
variant && change_dump
refuses "a damaged file" "The backup is damaged" "$root/variant" "${secrets[@]}"
new_sums
refuses "a changed dump with a new list of checksums" "The signature of the backup is wrong" "$root/variant" "${secrets[@]}"
variant && forge "$root/stranger" true
refuses "a backup that another installation signed" "The signature of the backup is wrong" "$root/variant" "${secrets[@]}"
variant && echo more > "$root/variant/SHA256SUMS.more"
refuses "an extra file" "has files that its signed list does not name" "$root/variant" "${secrets[@]}"
variant && ln -s /etc/hostname "$root/variant/link"
refuses "a link" "links or folders that do not belong there" "$root/variant" "${secrets[@]}"
variant && rm "$root/variant/objects.enc"
refuses "missing stored files" "objects.enc is missing" "$root/variant" "${secrets[@]}"
variant && forge "$root/source" foreign_key
refuses "a key file for another key ring" "is not encrypted for this key ring" "$root/variant" "${secrets[@]}"
variant && forge "$root/source" linked_key
refuses "a link among the key files" "have an entry that does not belong there" "$root/variant" "${secrets[@]}"
variant && forge "$root/source" other_name
refuses "a foreign name among the key files" "have an entry that does not belong there" "$root/variant" "${secrets[@]}"
variant && forge "$root/source" from_the_future
refuses "a newer version" "The backup comes from a newer version" "$root/variant" "${secrets[@]}"
mkdir "$root/same"
cp "$root/source/settings.env" "$root/same/settings.env"
target="$root/same" refuses "the name of the original" "is that of the original" "$root/backup" "${secrets[@]}"
printf '%s\n' '#!/bin/sh' 'echo Filesystem' 'echo "disk 9 9 0 100% /"' > "$root/no-space/df"
chmod +x "$root/no-space/df"
PATH="$root/no-space:$PATH" refuses "too little space" "Set TMPDIR to a folder with more space" "$root/backup" "${secrets[@]}"
# This one is found only after the database is there, so the restore has to take away what it began.
variant && forge "$root/source" without_objects
refuses "a missing stored file" "The backup lacks a stored file that the database names" "$root/variant" "${secrets[@]}"

echo "# Restore into an empty installation"
variant
restore_start="$(now)"
restore "$root/variant" "${secrets[@]}" > "$root/restore.log" 2>&1 &
background=$!
is_checked() { grep -c '^Restore of' "$root/restore.log"; }
patience=120 check "the backup is accepted" eventually 1 is_checked
# Everything was checked by now. Whoever changes the folder from here on must not reach the new installation.
for file in "$root"/variant/*; do echo changed > "$file"; done
code=0
wait "$background" || code=$?
background=""
restore_seconds="$(since "$restore_start")"
if [[ "$code" != 0 ]]; then tail -30 "$root/restore.log" >&2; echo "The restore ended with $code." >&2; exit 1; fi
check "the private copy of the backup is gone" equals "" "$(ls "$root/private")"
installation copy
server certificate > "$work/authority.crt"

echo "# Comparison"
facts() { # What people see. The time of the answer differs, everything else must not.
  local path south_path north_path
  south_path="$(organization south)"
  north_path="$(organization north)"
  for path in "$url/api/v1/me" "$url/api/v1/labels/$label" "$south_path/assets/$asset/files" "$south_path/assets/$asset/labels/current" \
    "$south_path/work-orders/$running" "$south_path/work-orders/$running/time-entries" "$south_path/work-orders/$open" \
    "$south_path/work-orders?facilityId=$facility&pageSize=100" "$south_path/work-orders?facilityId=$facility&status=InProgress" \
    "$south_path/work-orders?facilityId=$facility&search=$(encoded "$dotless")" "$south_path/sla/calendars" "$south_path/sla/policies" \
    "$south_path/reports/work-orders?facilityId=$facility&$period" "$south_path/reports/work-orders?facilityId=$facility" \
    "$south_path/dashboard?facilityId=$facility&$period"; do
    fact south "$path"
  done
  fact north "$url/api/v1/me"
  fact north "$north_path/work-orders"
  fact north "$north_path/work-orders/$north_work"
  # What the other organization has, seen from here.
  fact north "$south_path/work-orders/$running"
  fact north "$url/api/v1/labels/$label"
  fact south "$north_path/work-orders/$north_work"
}
fact() { # <slug> <address>
  echo "== $1 ${2#"$url"}"
  as "$1" --write-out '\n%{http_code}\n' "$2" | python3 -c '
import json, sys
*body, code = sys.stdin.read().strip().split("\n")
def without_time(value):
    if isinstance(value, dict):
        # The minutes that are left go on between the two looks. The time at which the work is due has to be the same.
        return {
            key: item is not None if key == "remainingMinutes" else without_time(item)
            for key, item in value.items() if key not in ("asOf", "traceId")
        }
    return [without_time(item) for item in value] if isinstance(value, list) else value
print(code)
print(json.dumps(without_time(json.loads("\n".join(body) or "null")), indent=1, sort_keys=True))'
}
digests() { # What the database holds, without what the restore ends on purpose.
  local table
  for table in identity.role_assignments identity.memberships org.asset_labels org.location_labels org.assets \
    org.facilities org.locations org.time_entries org.sla_periods org.sla_policies org.work_calendars org.work_types; do
    database "select '$table', count(*), md5(string_agg(entry::text, '|' order by entry::text)) from $table entry"
  done
  database "select 'work', count(*), md5(string_agg(entry::text, '|' order by id)) from org.work_orders entry where facility_id = '$facility'"
  # One line for each rule, so that a difference names it. PostgreSQL writes a list of texts in another form after it has
  # read its own dump: (ARRAY['A'::character varying])::text[] becomes ARRAY[('A'::character varying)::text]. Only these
  # two forms count as the same.
  database "select 'rule', schemaname, tablename, policyname, regexp_replace(regexp_replace(entry::text,
      '\\(ARRAY\\[([^]]*)\\]\\)::text\\[\\]', 'ARRAY[\\1]', 'g'),
      '\\((''[^'']*''::character varying)\\)::text', '\\1', 'g')
    from pg_policies entry order by schemaname, tablename, policyname"
  database "select 'tables', count(*), md5(string_agg(concat(oid::regclass, relrowsecurity, relforcerowsecurity,
    pg_get_userbyid(relowner)), '|' order by oid::regclass::text)) from pg_class
    where relkind = 'r' and relnamespace::regnamespace::text in ('platform', 'identity', 'org', 'migrations')"
  database "select 'rights', count(*), md5(string_agg(entry::text, '|' order by entry::text)) from (
    select grantee, table_schema, table_name, column_name, privilege_type from information_schema.column_privileges union all
    select grantee, table_schema, table_name, '', privilege_type from information_schema.table_privileges) entry
    where grantee like 'proteofm%'"
}
same() { diff "$1" "$2" > "$root/difference" || { head -40 "$root/difference" >&2; return 1; }; }
installation source
facts > "$root/facts.source"
digests > "$root/digests.source"
original_sum="$(file_sum "$harmless")"
installation copy
check "a session of the original does not open the copy" equals 401 "$(status --cookie "$root/source/work/south" "$url/api/v1/me")"
digests > "$root/digests.copy"
enter north
enter south
facts > "$root/facts.copy"
check "people see the same: account, permissions, label, work, lists, SLA, reports, other organization" \
  same "$root/facts.source" "$root/facts.copy"
check "the comparison saw answers and refusals" equals "18 200" "$(grep -xE '200' "$root/facts.copy" | sort | uniq -c | xargs)"
check "the database holds the same rows, rules and rights" same "$root/digests.source" "$root/digests.copy"
check "the label opens its asset" equals "$asset" "$(as south "$url/api/v1/labels/$label" | value assetId)"
check "the file is the one that was added" equals "$(sha256 < "$root/source/work/harmless.pdf")" "$original_sum"
check "the restored file has the same content" equals "$original_sum" "$(file_sum "$harmless")"
check "the preview of the picture is there" equals 200 "$(file_status "$photo/thumbnail")"
check "the refused file stays closed" equals '"code":"file.scan_refused"' "$(held "$harmful")"
check "without an organization the application reads no work" equals 0 \
  "$(compose exec -T database psql --username proteofm_api --dbname proteofm --no-align --tuples-only \
    --command "select count(*) from org.work_orders" 2> /dev/null || true)"

confirmed="$(python3 tools/recovery-traffic.py confirmed "$root/traffic" "$created_at")"
check "people worked before the moment of the backup" contains uuid "$confirmed"
lost="$(database \
  "select count(*) from (values $confirmed) confirmed (id)
   where not exists (select from org.work_orders where work_orders.id = confirmed.id)")"
check "nothing that was confirmed before the backup is lost" equals 0 "$lost"

version="$(as south "$(organization south)/work-orders/$running" | value version)"
send south --json "{\"version\":$version,\"solution\":\"The seal is new\",\"closureCodeId\":null}" \
  "$(organization south)/work-orders/$running/submit" > "$work/answer"
check "the work goes on in the copy" equals PendingReview "$(as south "$(organization south)/work-orders/$running" | value status)"
check "new work gets a number" contains '"number"' "$(new_work south "$facility" High "Made in the copy" null)"

echo "# Outside notifications"
messages() { curl --silent --show-error "$mailbox/api/v1/messages" | value total; }
mail_state() { database "select count(*) from platform.outbox where id in ($mails) and $1"; }
check "mail is off" contains "Outbound__Paused=true" "$(grep '^Outbound__' "$PROTEOFM_STATE/settings.env")"
sleep 20
check "the waiting mail waits" equals 2 "$(mail_state "processed_at is null and dead_lettered_at is null")"
check "nothing was sent" equals 0 "$(messages)"
check "the mailed link does not open the copy" equals 0 "$(database "$link_works")"
server outbound on > "$root/outbound.log" 2>&1
check "turning mail on sets the old mail aside" equals 2 "$(mail_state "dead_lettered_at is not null")"
sleep 20
check "and sends none of it" equals 0 "$(messages)"
server migrator retry-dead-letters --all > "$root/outbound.log" 2>&1
check "somebody can send it on purpose" eventually 2 messages
sleep 20
check "and it goes out once" equals 2 "$(messages)"

echo "# The limit finds a missing index"
# The key that the costs refer to begins with the same columns, so it would serve the request as well.
database "alter table org.time_entries drop constraint ak_time_entries_tenant_id_work_order_id_id cascade;
  drop index org.ix_time_entries_tenant_id_work_order_id" > "$work/answer"
check "without its index the same request reads too much" at_least "$((rows_limit + 1))" "$(rows_read)"

check "the source is as it was before the first restore" equals "$baseline" "$(source_state)"
installation source
check "the link still works in the source" equals 1 "$(database "$link_works")"

{
  note "Backup, in all" "$backup_seconds s"
  note "Pause of the worker" "$(manifest worker_paused_seconds) s"
  note "Longest time without a confirmed write of a person during the backup" "$(value gap <<< "$traffic") s"
  note "Longest answer during the backup" "$(value answer <<< "$traffic") s"
  note "Refused calls during the backup" "$(value refused <<< "$traffic") of $(value calls <<< "$traffic")"
  note "Downtime with a restore, from the command to healthy services" "$restore_seconds s"
  note "Confirmed writes before the backup that are missing" "$lost"
  note "Confirmed writes after the backup, which only a later backup has" "$(value later <<< "$traffic")"
  note "Size of the backup" "$(du -sk "$root/backup" | cut -f 1) KB, $(manifest stored_files) stored files"
  echo
  if ((failures == 0)); then echo "All checks passed."; else echo "$failures checks failed. Do not go live."; fi
} >> "$report"
cat "$report"
if ((failures > 0)); then echo "$failures checks failed" >&2; exit 1; fi
echo "The rehearsal passed."
