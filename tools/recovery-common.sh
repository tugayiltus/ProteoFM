# Shared by tools/backup.sh, tools/restore.sh and tools/test-recovery.sh. It is sourced, never run.
# shellcheck shell=bash
STATE="${PROTEOFM_STATE:-$PWD/deploy/.secrets}"
settings="$STATE/settings.env"
export backup_format=1
data_key=""  # Opens the encrypted files of one backup. It is never written anywhere without encryption.
ring_text="" # The key ring, when it does not come from $STATE.

fail() { echo "$*" >&2; exit 1; }
setting() { sed -n "s/^$1=//p" "$settings" | tail -n 1; }
manifest() { sed -n "s/^$2=//p" "$1/manifest" | head -n 1; }
compose() { tools/server.sh compose --progress quiet "$@"; }

sum_command=(sha256sum)
if ! command -v sha256sum > /dev/null; then sum_command=(shasum -a 256); fi
checksum() { "${sum_command[@]}" | cut -d ' ' -f 1; } # Of the standard input.

# Everything with content is encrypted. The manifest names versions, times and fingerprints only.
check_complete() { # <folder>
  local file
  for file in manifest data_key.enc SHA256SUMS SHA256SUMS.sig \
    counts.txt.enc database.dump.enc keys.tar.enc migrations.txt.enc objects.enc objects.txt.enc; do
    [[ -f "$1/$file" ]] || fail "Not a complete backup: $file is missing."
  done
}

[[ "$(openssl version)" =~ ^OpenSSL\ ([3-9]|[1-9][0-9])\. ]] || fail "OpenSSL 3 or newer is needed, not: $(openssl version)"

# Keys reach openssl through pipes. An argument could be read by other users, and a file could be left behind.
ring() { if [[ -n "$ring_text" ]]; then printf '%s\n' "$ring_text"; else cat "$STATE/key_ring"; fi; }
public_key() { openssl x509 -in <(ring) -noout -pubkey; }

new_data_key() { # <folder>
  data_key="$(openssl rand -hex 32)"
  printf '%s' "$data_key" | openssl pkeyutl -encrypt -certin -inkey <(ring) \
    -pkeyopt rsa_padding_mode:oaep -pkeyopt rsa_oaep_md:sha256 > "$1/data_key.enc"
}
open_data_key() { # <folder>
  data_key="$(openssl pkeyutl -decrypt -inkey <(ring) \
    -pkeyopt rsa_padding_mode:oaep -pkeyopt rsa_oaep_md:sha256 -in "$1/data_key.enc" 2> /dev/null)" \
    || fail "The data key of the backup cannot be opened."
}
data_cipher() { openssl enc -aes-256-cbc -pbkdf2 -md sha256 -pass file:<(printf '%s' "$data_key") "$@"; }
seal() { data_cipher -salt; }
unseal() { data_cipher -d < "$1/$2.enc"; } # <folder> <name without .enc>

# Encryption alone proves no origin, because everybody may know the certificate. So the private key signs the list of
# all files with their checksums.
signature() { openssl dgst -sha256 -sigopt rsa_padding_mode:pss -sigopt rsa_pss_saltlen:-1 "$@"; }
listed_files() { (cd "$1" && find . ! -name . ! -path ./SHA256SUMS ! -path ./SHA256SUMS.sig | LC_ALL=C sort); } # <folder>
sign_files() { # <folder>
  local list
  list="$(listed_files "$1" | (cd "$1" && tr '\n' '\0' | xargs -0 "${sum_command[@]}"))"
  printf '%s\n' "$list" > "$1/SHA256SUMS"
  signature -sign <(ring) -out "$1/SHA256SUMS.sig" "$1/SHA256SUMS"
}

# The fingerprint of the key ring is that of its public certificate, so it tells nothing about the private key. The
# others are mixed with the private key: whoever reads a manifest cannot try out passwords against them.
fingerprint() { # <file in $STATE>
  if [[ "$1" == key_ring ]]; then
    openssl x509 -in <(ring) -outform DER | checksum
  else
    { ring; cat "$STATE/$1"; } | checksum
  fi
}

# Accepts only what the application writes: files with its names, no links and no folders, and keys that are encrypted
# for the certificate of this key ring.
check_key_files() { # <folder>
  local names entries entry name content own found number=0 previous=" "
  local guid='[0-9a-f]{8}(-[0-9a-f]{4}){3}-[0-9a-f]{12}'
  names="$(unseal "$1" keys.tar | tar -t -f - 2> /dev/null)" || fail "The key files of the backup cannot be read."
  entries="$(unseal "$1" keys.tar | tar -t -v -f - 2> /dev/null)" || fail "The key files of the backup cannot be read."
  own="$(openssl x509 -in <(ring) -outform DER | openssl base64 -A)"
  while read -r name; do
    number=$((number + 1))
    entry="$(printf '%s\n' "$entries" | sed -n "${number}p")"
    if ! [[ "$name" =~ ^(key-$guid|revocation-($guid|[0-9]{8}T[0-9]+Z))\.xml$ ]] || [[ "$previous" == *" $name "* ]] \
      || [[ "$entry" != -*" $name" || "$entry" == *" link to "* ]]; then
      fail "The key files of the backup have an entry that does not belong there: $(printf '%q' "$name")"
    fi
    previous+="$name "
    if [[ "$name" == key-* ]]; then
      content="$(unseal "$1" keys.tar | tar -x -O -f - "$name" | tr -d '[:space:]')"
      found="$(printf '%s' "$content" | grep -o '<X509Certificate>[^<]*' || true)"
      if [[ "$found" != "<X509Certificate>$own" || "$content" != *"<encryptedSecret"* || "$content" == *"<value>"* \
        || "$content" == *'requiresEncryption="true"'* ]]; then
        fail "The key file $name is not encrypted for this key ring."
      fi
    fi
  done < <(printf '%s\n' "$names")
}

# <read|write>. Runs tools/storage-objects.sh inside the storage, which has the access key as a secret. Never in a
# container of its own: Docker writes what such a container prints into a log on the disk, also stored files.
stored_objects() {
  compose exec -T storage sh -euc "$(< tools/storage-objects.sh)" sh "$1"
}

# One line for each table. It reads whatever tables there are, so a new one needs no change here.
export row_counts="SELECT schemaname || '.' || tablename || '=' || (xpath('/row/c/text()', query_to_xml(
  format('SELECT count(*) AS c FROM %I.%I', schemaname, tablename), false, true, '')))[1]::text
  FROM pg_tables WHERE schemaname IN ('platform', 'identity', 'org', 'migrations') ORDER BY 1"

sql() { # <argument of psql>...
  compose exec -T database psql --no-psqlrc --set ON_ERROR_STOP=1 --quiet --no-align --tuples-only \
    --username postgres --dbname proteofm "$@" < /dev/null
}
