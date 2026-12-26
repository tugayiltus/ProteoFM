# Shared by tools/backup.sh and tools/restore.sh. It is sourced, never run.
# shellcheck shell=bash
STATE="${PROTEOFM_STATE:-$PWD/deploy/.secrets}"
settings="$STATE/settings.env"
backup_format=1

fail() { echo "$*" >&2; exit 1; }
setting() { sed -n "s/^$1=//p" "$settings" | tail -n 1; }
manifest() { sed -n "s/^$2=//p" "$1/manifest" | head -n 1; }
compose() { tools/server.sh compose --progress quiet "$@"; }

sum_command=(sha256sum)
if ! command -v sha256sum > /dev/null; then sum_command=(shasum -a 256); fi
sums() { "${sum_command[@]}" "$@"; }

# The fingerprint of the key ring is that of its public certificate, so it tells nothing about the private key. The
# others are mixed with the private key: whoever reads a manifest cannot try out passwords against them.
fingerprint() { # <folder with the secrets> <file in it>
  if [[ "$2" == key_ring ]]; then
    openssl x509 -in "$1/key_ring" -outform DER | sums | cut -d ' ' -f 1
  else
    cat "$1/key_ring" "$1/$2" | sums | cut -d ' ' -f 1
  fi
}

# Runs curl beside the storage, signed with its key. The transfers come from standard input as lines of a curl
# configuration, and so does the key: arguments of a process can be read by others.
storage_transfers() { # <folder with the objects> <rw|ro>
  {
    printf 'user = "%s:%s"\n' "$(sed -n 's/.*"accessKey":"\([^"]*\)".*/\1/p' "$STATE/storage")" \
      "$(sed -n 's/.*"secretKey":"\([^"]*\)".*/\1/p' "$STATE/storage")"
    printf '%s\n' 'aws-sigv4 = "aws:amz:us-east-1:s3"' fail fail-early silent show-error create-dirs 'retry = 3'
    cat
  } | compose run --rm --no-deps --no-TTY --user "$(id -u):$(id -g)" --volume "$1:/objects:$2" \
    --entrypoint curl storage --config -
}

# One line for each table. It reads whatever tables there are, so a new one needs no change here.
row_counts="SELECT schemaname || '.' || tablename || '=' || (xpath('/row/c/text()', query_to_xml(
  format('SELECT count(*) AS c FROM %I.%I', schemaname, tablename), false, true, '')))[1]::text
  FROM pg_tables WHERE schemaname IN ('platform', 'identity', 'org', 'migrations') ORDER BY 1"

sql() { # <argument of psql>...
  compose exec -T database psql --no-psqlrc --set ON_ERROR_STOP=1 --quiet --no-align --tuples-only \
    --username postgres --dbname proteofm "$@" < /dev/null
}
