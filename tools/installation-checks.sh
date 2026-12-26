# Shared by tools/test-deployment.sh and tools/test-recovery.sh. It is sourced, never run.
# PROTEOFM_STATE, url and work choose the installation that the functions talk to.
# shellcheck shell=bash
: "${PROTEOFM_STATE:?}" "${url:?}" "${work:?}"
export failures=0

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

create_tenant() { # <slug> <password>
  printf '%s\n' "$2" | server migrator create-tenant --slug "$1" --name "Organization $1" --facility-code HQ \
    --facility-name Head --admin-email "admin@$1.test" --admin-name Ada 2> /dev/null
}

sign_in() { # <slug> <password> <cookie jar>
  local token
  rm -f "$3"
  token="$(call --cookie-jar "$3" "$url/api/v1/antiforgery" | python3 -c 'import json,sys; print(json.load(sys.stdin)["token"])')"
  # The password goes through a pipe: other users can read the arguments of a program.
  printf '{"organization":"%s","email":"admin@%s.test","password":"%s","code":null,"recoveryCode":null}' "$1" "$1" "$2" \
    | status --cookie "$3" --cookie-jar "$3" --header "X-CSRF-TOKEN: $token" --json @- "$url/api/v1/auth/local/sign-in"
}

# Writes harmless.pdf, harmful.pdf, deep.pdf, locked.pdf and photo.png into $work.
write_samples() {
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
}
