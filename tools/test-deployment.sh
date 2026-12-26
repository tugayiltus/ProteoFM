#!/usr/bin/env bash
# Starts a separate, empty installation (proteofm-test, ports 9080, 9443 and 9025), checks it as a whole and removes it.
# KEEP=1 leaves it running. SKIP_BUILD=1 uses the images of an earlier build.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

export PROTEOFM_STATE="$PWD/artifacts/deployment-test"
url=https://localhost:9443
mailbox=http://127.0.0.1:9025
work="$PROTEOFM_STATE/work"
password="$(openssl rand -hex 16)"
failures=0

server() { tools/server.sh "$@"; }
compose() { server compose "$@"; }
database() { compose exec -T database psql --username postgres --dbname proteofm --no-align --tuples-only --command "$1"; }
call() { curl --silent --show-error --max-time 20 --cacert "$work/authority.crt" "$@"; }
status() { call --output /dev/null --write-out '%{http_code}' "$@"; }

check() {
  local name="$1"
  shift
  if "$@"; then
    echo "ok      $name"
  else
    echo "FAILED  $name" >&2
    failures=$((failures + 1))
  fi
}
equals() { [[ "$1" == "$2" ]] || { echo "        expected '$1', got '$2'" >&2; return 1; }; }
contains() { grep -qiF -- "$1" <<< "$2" || { echo "        '$1' is missing" >&2; return 1; }; }
lacks() { if grep -qiF -- "$1" <<< "$2"; then echo "        '$1' must not appear" >&2; return 1; fi; }
# A container is unhealthy after three failed checks: up to 45 seconds with an interval of 10 and a limit of 5.
eventually() {
  local expected="$1" i
  shift
  for ((i = 0; i < ${patience:-60}; i++)); do
    if [[ "$("$@" 2> /dev/null)" == "$expected" ]]; then return 0; fi
    sleep 1
  done
  equals "$expected" "$("$@" 2>&1)"
}

remove() {
  # Only the project of this test, whose name is written into its own settings below.
  if [[ -f "$PROTEOFM_STATE/settings.env" ]]; then
    compose down --volumes --remove-orphans > /dev/null 2>&1
    rm -rf "$PROTEOFM_STATE"
  fi
}
finish() {
  local result=$?
  if [[ "${KEEP:-0}" == 1 ]]; then echo "Still running: $url (PROTEOFM_STATE=$PROTEOFM_STATE)"; else remove; fi
  exit "$result"
}

create_tenant() { # <slug> <password>
  printf '%s\n' "$2" | server migrator create-tenant --slug "$1" --name "Organization $1" --facility-code HQ \
    --facility-name Head --admin-email "admin@$1.test" --admin-name Ada 2> /dev/null
}

sign_in() { # <slug> <password> <cookie jar>
  local token
  rm -f "$3"
  token="$(call --cookie-jar "$3" "$url/api/v1/antiforgery" | python3 -c 'import json,sys; print(json.load(sys.stdin)["token"])')"
  status --cookie "$3" --cookie-jar "$3" --header "X-CSRF-TOKEN: $token" --json \
    "{\"organization\":\"$1\",\"email\":\"admin@$1.test\",\"password\":\"$2\",\"code\":null,\"recoveryCode\":null}" \
    "$url/api/v1/auth/local/sign-in"
}

browser_tests() { # <spec> <project>...
  local spec="$1" project projects=()
  shift
  for project in "$@"; do projects+=("--project=$project"); done
  # The filter is compared with the whole path, and a folder above the project can have the name of a test.
  PROTEOFM_URL="$url" PROTEOFM_MAILBOX="$mailbox" PROTEOFM_PASSWORD="$password" \
    PROTEOFM_SESSIONS="$work" \
    npm --prefix web exec -- playwright test --config web/playwright.live.config.ts "/live/$spec.spec.ts" "${projects[@]}"
}

remove
trap finish EXIT
mkdir -p "$work"
chmod 700 "$PROTEOFM_STATE"
sed -e 's/=proteofm-v2$/=proteofm-test/' -e 's/8080/9080/' -e 's/8443/9443/' -e 's/=8025/=9025/' \
  -e 's/172\.30\.94\./172.30.95./' deploy/example.env > "$PROTEOFM_STATE/settings.env"
chmod 600 "$PROTEOFM_STATE/settings.env"
server setup
openssl req -x509 -newkey rsa:2048 -nodes -days 1 -subj "/CN=Directory authority" -keyout /dev/null \
  -out "$PROTEOFM_STATE/certificates/directory.pem" 2> /dev/null
if [[ "${SKIP_BUILD:-0}" != 1 ]]; then server build > "$work/build.log" 2>&1 || { tail -30 "$work/build.log" >&2; exit 1; }; fi

echo "# Cold start on empty volumes"
server restart > "$work/start.log" 2>&1 || {
  tail -30 "$work/start.log" >&2
  compose ps --all >&2
  compose logs --no-color --tail 25 >&2
  exit 1
}
server certificate > "$work/authority.crt"
check "the web client is served over HTTPS" equals 200 "$(status "$url/")"
check "HTTP leads to HTTPS" equals "$url/" "$(curl -s -o /dev/null -w '%{redirect_url}' http://localhost:9080/)"
check "a page address of the client works" equals 200 "$(status "$url/profile")"
check "a page of an asset works after a reload" equals 200 "$(status "$url/assets/new")"
old_address="/varliklar/yeni"
check "an old address opens the client" equals 200 "$(status "$url$old_address")"
check "an unknown file is not answered with the client" equals 404 "$(status "$url/assets/missing.js")"
check "trial pages are not published" lacks "trial" "$(compose exec -T gateway sh -c 'ls /srv/assets; cat /srv/assets/index*.js')"
headers="$(call --head "$url/")"
for header in "content-security-policy: default-src 'none'; script-src 'self';" "x-content-type-options: nosniff" "frame-ancestors 'none'" \
  "referrer-policy: strict-origin-when-cross-origin" "permissions-policy: camera=(self)" "cache-control: no-cache"; do
  check "header $header" contains "$header" "$headers"
done
answer="$(call --output /dev/null --dump-header - "$url/api/v1/antiforgery")"
for header in "content-security-policy: default-src 'none'; script-src 'self';" "frame-ancestors 'none'" \
  "strict-transport-security: max-age=" "x-content-type-options: nosniff" "referrer-policy: strict-origin-when-cross-origin"; do
  check "an answer of the API has the header $header" contains "$header" "$answer"
done
check "another server name gets no answer of the API" lacks '"token"' \
  "$(call --header "Host: attacker.example" "$url/api/v1/antiforgery")"
check "the server does not name its software" lacks "server: " "$headers"
check "health of the API is not public" lacks Healthy "$(call "$url/health/ready")"

echo "# Isolation"
check "only the gateway and the test mailbox have ports" equals "gateway mail" "$(docker ps \
  --filter label=com.docker.compose.project=proteofm-test --format '{{.Label "com.docker.compose.service"}} {{.Ports}}' \
  | awk '/->/ { print $1 }' | sort | xargs)"
# Docker replaces the address of an IPv6 client by its own, and all of them would share one limit.
check "the gateway keeps the address of each client" lacks "[::]" "$(docker ps \
  --filter label=com.docker.compose.project=proteofm-test --filter label=com.docker.compose.service=gateway \
  --format '{{.Ports}}')"
for service in gateway api worker scanner scanner-updates images; do
  check "$service does not run as root" lacks "uid=0" "$(compose exec -T "$service" id)"
done
environment="$(compose ps --all --quiet | xargs docker inspect)"
for secret in admin owner api worker; do
  check "password $secret is not in the container settings" \
    lacks "$(cat "$PROTEOFM_STATE/database_$secret")" "$environment"
done
for pair in "database-api api database" "database-worker database worker" "storage-api api storage" \
  "storage-worker storage worker" "images api images"; do
  network="proteofm-test_${pair%% *}"
  check "only two services share the network ${pair%% *}" equals "${pair#* }" "$(docker ps --filter "network=$network" \
    --format '{{.Label "com.docker.compose.service"}}' | sort | xargs)"
  check "the network ${pair%% *} has no way out" equals true "$(docker network inspect --format '{{.Internal}}' "$network")"
done
check "the database has no other way out" equals "database-api database-migrate database-worker" \
  "$(docker inspect --format '{{range $name, $_ := .NetworkSettings.Networks}}{{$name}} {{end}}' \
    "$(compose ps --quiet database)" | sed 's/proteofm-test_//g' | xargs)"
check "the network database-migrate has no way out" equals true \
  "$(docker network inspect --format '{{.Internal}}' proteofm-test_database-migrate)"
for service in api worker; do
  refusal="$(compose run --rm --no-deps --no-TTY --env Installation__Development=false "$service" 2>&1 || true)"
  check "without the setting for development the $service refuses the example" contains "Mail__Security must be" "$refusal"
done
check "only the worker reaches the scanner" equals "scanner worker" "$(docker ps --filter network=proteofm-test_scan \
  --format '{{.Label "com.docker.compose.service"}}' | sort | xargs)"
check "the scanner has no way out" equals true "$(docker network inspect --format '{{.Internal}}' proteofm-test_scan)"
check "storage refuses requests without a key" equals 403 "$(compose exec -T storage \
  curl -s -o /dev/null -w '%{http_code}' http://storage:8333/proteofm/)"
check "storage keeps its administration to itself" equals closed \
  "$(compose exec -T api sh -c 'nc -z -w 2 storage 9333 || nc -z -w 2 storage 8888 || echo closed')"
for address in http://storage:18333/ https://storage:18333/; do
  check "storage takes no orders over ${address%%:*} without a certificate" equals 000 "$(compose exec -T storage \
    curl -sk --http2-prior-knowledge -o /dev/null -w '%{http_code}' "$address" || true)"
done
read -r key secret < <(python3 -c 'import json,sys; c=json.load(open(sys.argv[1]))["identities"][0]["credentials"][0]; print(c["accessKey"], c["secretKey"])' "$PROTEOFM_STATE/storage")
s3() { compose exec -T storage curl -s --aws-sigv4 aws:amz:us-east-1:s3 --user "$key:$secret" "$@"; }
check "storage keeps a file" equals 200 "$(s3 -o /dev/null -w '%{http_code}' -X PUT --data-binary kept \
  http://storage:8333/proteofm/check.txt)"

check "the API finds the authority of a directory server" contains .0 "$(compose exec -T api ls /certificates)"
check "the API uses that folder" contains "TrustedCertificatesPath=/certificates" "$(compose exec -T api env)"
other="$work/other"
mkdir -p "$other"
sed 's/^COMPOSE_PROJECT_NAME=.*/COMPOSE_PROJECT_NAME=proteofm-test-other/' "$PROTEOFM_STATE/settings.env" > "$other/settings.env"
check "another installation does not take used ports" contains "Port 9443 is in use" \
  "$(PROTEOFM_STATE="$other" tools/server.sh restart 2>&1)"

echo "# First administrator"
check "an organization is created" contains "north" "$(create_tenant north "$password")"
check "creating it again changes nothing" contains "already exists" "$(create_tenant north another-long-password)"
for organization in south chromium webkit; do
  check "organization $organization is created" contains "$organization" "$(create_tenant "$organization" "$password")"
done
check "there are four organizations" equals 4 "$(database 'select count(*) from platform.tenants')"
check "the repeated password was not taken" equals 401 "$(sign_in north another-long-password "$work/refused")"
check "the administrator signs in" equals 204 "$(sign_in south "$password" "$work/south")"
check "the session works" equals 200 "$(status --cookie "$work/south" "$url/api/v1/me")"

echo "# Demo"
demo="$(server demo 2> "$work/demo.log" || true)"
demo_password="$(cat "$PROTEOFM_STATE/demo_password" 2> /dev/null || true)"
check "the demo has two organizations" equals 2 \
  "$(database "select count(*) from platform.tenants where slug like 'demo-%'")"
check "the demo does not print its password" lacks "${demo_password:-no password was written}" "$demo$(cat "$work/demo.log")"
server demo > /dev/null 2>&1 || true
for organization in demo-north demo-south; do
  check "$organization accepts its administrator, also after a repeat" equals 204 \
    "$(sign_in "$organization" "$demo_password" "$work/$organization")"
done

echo "# A person in a browser"
check "mail, password, profile" browser_tests journey chromium webkit
check "a request becomes work" browser_tests work chromium webkit
# The tests before have used up the attempts to sign in of this minute, and six more people join now.
sleep 60
check "work is done, reviewed and opened again" browser_tests field chromium webkit
check "opening work again leaves its first period of the target as it was" equals 2 "$(database \
  "select count(*) from org.sla_periods first join org.sla_periods second using (tenant_id, work_order_id)
   join platform.tenants on tenants.id = tenant_id
   where slug in ('chromium', 'webkit') and not first.is_reopened and second.is_reopened
   and first.responded_at is not null and first.ended_at <= second.started_at and second.ended_at is null")"
check "every event is delivered" eventually 0 database \
  'select count(*) from platform.outbox where processed_at is null'

echo "# Files"
organization="$url/api/v1/orgs/$(database "select id from platform.tenants where slug = 'south'")"
south() { call --cookie "$work/south" "$@"; }
token="$(south --cookie-jar "$work/south" "$url/api/v1/antiforgery" | python3 -c 'import json,sys; print(json.load(sys.stdin)["token"])')"
send() { # Prints the id of what was made, or ends with the answer of the API.
  south --header "X-CSRF-TOKEN: $token" "$@" | python3 -c '
import json, sys
answer = sys.stdin.read()
try:
    print(json.loads(answer)["id"])
except (ValueError, KeyError):
    sys.exit(f"The API answered: {answer}")'
}
upload() { # <name>
  send --header "Content-Type: application/pdf" --data-binary "@$work/$1.pdf" "$organization/assets/$asset/files?name=$1.pdf"
}
opens() { south --output /dev/null --write-out '%{http_code}' "$organization/files/$1/content"; } # <file>
held() { south "$organization/files/$1/content" | grep -ao '"code":"file[^"]*"'; } # <file>
facility="$(send --json '{"kind":"Facility","parentId":null,"code":"DOCK","name":"Dock","timeZone":"Europe/Istanbul"}' \
  "$organization/locations")"
category="$(send --json '{"code":"PUMP","name":"Pumps"}' "$organization/asset-categories")"
asset="$(send --json "{\"facilityId\":\"$facility\",\"code\":\"P1\",\"name\":\"Pump\",\"categoryId\":\"$category\",\"criticality\":\"Low\"}" \
  "$organization/assets")"
# The samples are made here, so that no file of the project holds something that a scanner removes. The harmless text
# that every scanner finds is joined from two parts.
echo closed > "$work/secret.txt"
(cd "$work" && zip -q -P "$(openssl rand -hex 8)" secret.zip secret.txt)
python3 - "$work" << 'PYTHON'
import io, pathlib, sys, zipfile, zlib
work = pathlib.Path(sys.argv[1])

def write_pdf(name, attachment):
    packed = zlib.compress(attachment)
    objects = [
        b"<</Type/Catalog/Pages 2 0 R/Names<</EmbeddedFiles<</Names[(a)4 0 R]>>>>>>",
        b"<</Type/Pages/Kids[3 0 R]/Count 1>>",
        b"<</Type/Page/Parent 2 0 R/MediaBox[0 0 200 200]>>",
        b"<</Type/Filespec/F(a)/EF<</F 5 0 R>>>>",
        b"<</Type/EmbeddedFile/Filter/FlateDecode/Length %d>>\nstream\n%s\nendstream" % (len(packed), packed),
    ]
    content, places = b"%PDF-1.7\n", []
    for number, body in enumerate(objects, 1):
        places.append(len(content))
        content += b"%d 0 obj\n%s\nendobj\n" % (number, body)
    table = b"".join(b"%010d 00000 n \n" % place for place in places)
    content += b"xref\n0 6\n0000000000 65535 f \n%strailer\n<</Size 6/Root 1 0 R>>\nstartxref\n%d\n%%%%EOF\n" % (table, len(content))
    (work / name).write_bytes(content)

def pack(content):
    archive = io.BytesIO()
    with zipfile.ZipFile(archive, "w") as writer:
        writer.writestr("a.zip", content)
    return archive.getvalue()

deep = b"harmless"
for _ in range(40):
    deep = pack(deep)
def chunk(kind, body):
    return len(body).to_bytes(4, "big") + kind + body + zlib.crc32(kind + body).to_bytes(4, "big")

# A grey picture, 64 by 64.
header = (64).to_bytes(4, "big") * 2 + bytes([8, 0, 0, 0, 0])
pixels = zlib.compress((b"\0" + b"\x80" * 64) * 64)
(work / "photo.png").write_bytes(
    b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", header) + chunk(b"IDAT", pixels) + chunk(b"IEND", b""))
write_pdf("harmless.pdf", b"harmless")
write_pdf("harmful.pdf", b"X5O!P%@AP[4\\PZX54(P^)7CC)7}$EICAR-STANDARD-" + b"ANTIVIRUS-TEST-FILE!$H+H*")
write_pdf("deep.pdf", deep)
write_pdf("locked.pdf", (work / "secret.zip").read_bytes())
PYTHON
harmless="$(upload harmless)"
harmful="$(upload harmful)"
deep="$(upload deep)"
locked="$(upload locked)"
check "a harmless file opens after its check" eventually 200 opens "$harmless"
check "a harmful file is refused" eventually '"code":"file.scan_refused"' held "$harmful"
check "a file beyond the limits of the scanner stays closed" eventually '"code":"file.scan_uncheckable"' held "$deep"
check "a file with a password stays closed" eventually '"code":"file.scan_uncheckable"' held "$locked"
check "the person who added them is told" eventually 3 database \
  "select count(*) from org.notifications where kind in ('FileRefused', 'FileUncheckable')
   and file_id in ('$harmful', '$deep', '$locked')"

echo "# Restart"
server restart >> "$work/start.log" 2>&1
check "the session of the API survives" equals 200 "$(status --cookie "$work/south" "$url/api/v1/me")"
ring="$(compose exec -T api sh -c 'cat /keys/key-*.xml')"
check "the shared keys are encrypted on the disk" contains "encryptedSecret" "$ring"
check "no shared key is readable on the disk" lacks "<value>" "$ring"
check "the session of the browser survives" browser_tests restart chromium webkit
check "the certificate stays the same" equals "$(cat "$work/authority.crt")" "$(server certificate)"
check "storage still has the file" equals kept "$(s3 http://storage:8333/proteofm/check.txt)"

echo "# Database outage"
health() { docker inspect --format '{{.State.Health.Status}}' "$(compose ps --quiet "$1")"; }
compose stop database > /dev/null 2>&1
check "a request fails with a clear answer" contains '"code":"server.error"' \
  "$(call --cookie "$work/south" "$url/api/v1/me")"
check "the API reports that it is not ready" eventually unhealthy health api
compose start database > /dev/null 2>&1
check "the API recovers" eventually healthy health api
check "the session works again" equals 200 "$(status --cookie "$work/south" "$url/api/v1/me")"

echo "# Scanner outage"
compose stop scanner > /dev/null 2>&1
delayed="$(upload harmless)"
check "a file stays closed without the scanner" eventually '"code":"file.scan_failed"' held "$delayed"
check "a file that was checked before still opens" equals 200 "$(opens "$harmless")"
compose start scanner > /dev/null 2>&1
# The scanner loads its signatures again, and the pause between two tries has grown.
patience=400
check "the file opens when the scanner is back" eventually 200 opens "$delayed"
unset patience

echo "# Images"
upload_photo() {
  south --header "X-CSRF-TOKEN: $token" --header "Content-Type: image/png" --data-binary "@$work/photo.png" \
    "$organization/assets/$asset/files?name=photo.png"
}
photo_id() { python3 -c 'import json,sys; print(json.load(sys.stdin).get("id", ""))'; }
inside() { compose exec -T images "$@"; }
container="$(compose ps --quiet images)"
photo="$(upload_photo | photo_id)"
check "a photo opens after its check" eventually 200 opens "$photo"
check "the preview of a photo opens too" equals 200 "$(south --output /dev/null --write-out '%{http_code}' \
  "$organization/files/$photo/thumbnail")"

about="$(docker inspect --format '{{json .Config.Env}} {{json .Mounts}}' "$container")"
for setting in Database Storage DataProtection Mail /run/secrets '"Source"'; do
  check "the image service has nothing of: $setting" lacks "$setting" "$about"
done
check "the image service has one network" equals proteofm-test_images \
  "$(docker inspect --format '{{range $name, $_ := .NetworkSettings.Networks}}{{$name}} {{end}}' "$container" | xargs)"
for target in "database 5432" "storage 8333" "worker 8080" "scanner 3310" "gateway 8443" "1.1.1.1 443"; do
  read -r host port <<< "$target"
  addresses="$host"
  if [[ "$host" != 1.1.1.1 ]]; then
    # A name that is not known here proves little, so the addresses are tried too.
    addresses+=" $(docker inspect --format '{{range .NetworkSettings.Networks}}{{.IPAddress}} {{end}}' \
      "$(compose ps --quiet "$host")")"
  fi
  for address in $addresses; do
    check "the image service cannot reach $host" equals closed \
      "$(inside sh -c "nc -z -w 2 $address $port 2> /dev/null && echo open || echo closed")"
  done
done
check "the image service cannot look up a name outside" equals unknown \
  "$(inside sh -c 'nslookup example.com > /dev/null 2>&1 && echo known || echo unknown')"
# With a name that the API accepts. Any other name is refused before the address of the caller counts.
for path in health/ready api/v1/me; do
  check "the API does not answer to the image service at $path" contains "403 Forbidden" \
    "$(inside wget -q -O - --header "Host: localhost" --header "X-Forwarded-For: 127.0.0.1" \
      "http://api:8080/$path" 2>&1 || true)"
done

limits="$(inside cat /proc/1/status | tr '\t' ' ')"
for limit in "Seccomp: 2" "NoNewPrivs: 1" "CapEff: 0000000000000000" "CapBnd: 0000000000000000"; do
  check "the kernel holds the image service: $limit" contains "$limit" "$limits"
done
check "the image service cannot write a file" equals refused \
  "$(inside sh -c '{ touch /x || touch /tmp/x || touch /app/x; } 2> /dev/null && echo written || echo refused')"
check "nobody in the container reads the memory of the service" equals closed \
  "$(inside sh -c 'cat /proc/1/environ > /dev/null 2>&1 && echo open || echo closed')"
started() { docker inspect --format '{{.State.StartedAt}} {{.State.Running}}' "$container"; }
before="$(started)"
inside sh -c 'kill -KILL 1; kill -TERM 1; kill -INT 1; kill -QUIT 1; kill -HUP 1' > /dev/null 2>&1 || true
sleep 3
check "nobody in the container ends the service" equals "$before" "$(started)"

leftovers() { docker top "$container" -o pid,args | grep -c "sleep 600" || true; }
compose exec -d images sh -c 'sleep 600 & sleep 600 & wait'
check "something of an earlier image is still there" eventually 3 leftovers
upload_photo > /dev/null
check "nothing of it is left for the next image" equals 0 "$(leftovers)"
check "the service itself goes on" equals "$before" "$(started)"

compose stop images > /dev/null 2>&1
stored="$(database "select count(*) from org.files")"
check "without the image service a photo is refused" contains '"code":"images.unavailable"' "$(upload_photo)"
check "nothing of it is stored" equals "$stored" "$(database "select count(*) from org.files")"
check "a document is still taken" eventually 200 opens "$(upload harmless)"
check "a photo from before still opens" equals 200 "$(opens "$photo")"
compose start images > /dev/null 2>&1
check "the image service recovers" eventually healthy health images
check "a photo is taken again" eventually 200 opens "$(upload_photo | photo_id)"

echo "# Leaving"
# People join a second organization by invitation, which does not exist yet. Until then the test adds the membership.
database "insert into identity.memberships (id, tenant_id, user_id, is_active, is_emergency_admin, created_at, version)
  select gen_random_uuid(), t.id, m.user_id, true, false, now(), 1
  from platform.tenants t, identity.memberships m join platform.tenants o on o.id = m.tenant_id
  where t.slug = 'south' and o.slug in ('chromium', 'webkit')" > /dev/null
check "another organization, sign-out" browser_tests leave chromium webkit

echo "# Limits"
codes="$(for _ in $(seq 1 130); do printf 'url="%s/api/v1/auth/oidc/%s/callback?code=secret-code"\noutput=/dev/null\n' "$url" \
  00000000-0000-0000-0000-000000000001; done | call --write-out '%{http_code}\n' --config - | sort | uniq -c)"
check "a flood of provider sign-ins is stopped" contains " 429" "$codes"
for path in API/v1/Auth/OIDC/00000000-0000-0000-0000-000000000001/Callback \
  api/v1/auth/oidc/00000000-0000-0000-0000-000000000001/callback/; do
  check "another spelling does not avoid the limit" equals 429 "$(status "$url/$path?code=secret-code")"
done
codes="$(for number in $(seq 1 45); do
  south --output /dev/null --write-out '%{http_code}\n' --header "X-CSRF-TOKEN: $token" \
    --header "X-Forwarded-For: 198.51.100.$number" --json '{"organization":"nowhere","email":"nobody@nowhere.test"}' \
    "$url/api/v1/auth/password/forgot"
done | sort | uniq -c)"
check "a client cannot avoid the limit with another address in a header" contains " 429" "$codes"
limited="$(call --include "$url/api/v1/auth/oidc/00000000-0000-0000-0000-000000000001/callback")"
check "the answer has a code" contains '"code":"rate_limited"' "$limited"
check "the answer says when to retry" contains "retry-after:" "$limited"
check "other requests still work" equals 200 "$(status --cookie "$work/south" "$url/api/v1/me")"
head -c 2000000 /dev/zero > "$work/large"
check "a huge request is refused" equals 413 "$(status --data-binary "@$work/large" "$url/api/v1/auth/local/sign-in")"
upload="$url/api/v1/orgs/00000000-0000-0000-0000-000000000001/settings/logo"
head -c 23000000 /dev/zero > "$work/larger"
check "a file may be larger than other requests" lacks '"status":413' "$(call --data-binary "@$work/large" "$upload")"
evidence="$url/api/v1/orgs/00000000-0000-0000-0000-000000000001/work-orders/00000000-0000-0000-0000-000000000002/files?name=photo"
check "a photo of work may be larger too" lacks '"status":413' "$(call --data-binary "@$work/large" "$evidence")"
import="$url/api/v1/orgs/00000000-0000-0000-0000-000000000001/imports/preview"
head -c 3500000 /dev/zero > "$work/import"
check "an import may be larger than other requests" lacks '"status":413' "$(call --data-binary "@$work/large" "$import")"
check "an import may not be as large as a photo" contains '"code":"import.file_too_large"' "$(call --data-binary "@$work/import" "$import")"
check "a file that is too large is refused with a code" contains '"code":"file.too_large"' "$(call --data-binary "@$work/larger" "$upload")"

echo "# Logs"
# The value is joined by the database, so only the details of the error could hold it as a whole.
database "create temp table twice (value text unique); insert into twice select 'row-' || 'value' from generate_series(1, 2)" \
  > /dev/null 2>&1 || true
logs="$(compose logs --no-color 2>&1)"
for private in "$password" "admin@north.test" "admin@south.test" "admin@webkit.test" "secret-code" "reset-password#"; do
  check "logs do not hold ${private/$password/the password}" lacks "$private" "$logs"
done
check "the database reports a refused row" contains "duplicate key value" "$logs"
check "the database does not repeat the values of the row" lacks "row-value" "$logs"
check "the worker reports the state of the outbox" contains "Outbox: " "$logs"
check "the scanner stops every sample of the worker" lacks "passes samples that it has to stop" "$logs"
# The worker reports once a minute since its last start, and a report waits for a scanner that is still loading.
reports_files() { if compose logs --no-color worker 2>&1 | grep -F "Files: " > /dev/null; then echo yes; fi; }
patience=180
check "the worker reports the state of the files" eventually yes reports_files
unset patience
check "the API reports the time of requests" contains "GET /api/v1/me 200 " "$logs"
check "the outage is in the logs" contains "worker" "$(grep -iE 'error|fail' <<< "$logs")"

if ((failures > 0)); then
  echo "$failures checks failed." >&2
  exit 1
fi
echo "The deployment works."
