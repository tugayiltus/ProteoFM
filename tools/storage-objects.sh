#!/bin/sh
# Runs inside the container of the storage, never by hand. See tools/recovery-common.sh.
#   read    takes lines "<size> <name>" and writes for each one the same line and the content of the file
#   write   takes that stream and stores the files. It writes the line of each stored file
# One file at a time lies in the memory of the container, never on a disk.
set -eu

access() { sed -n "s/.*\"$1\":\"\([^\"]*\)\".*/\1/p" /run/secrets/storage; }
umask 077
memory="$(mktemp -d /dev/shm/proteofm.XXXXXX)"
trap 'rm -f "$memory/curl" "$memory/object"; rmdir "$memory"' EXIT
trap 'exit 1' HUP INT PIPE TERM
printf '%s\n' "user = \"$(access accessKey):$(access secretKey)\"" 'aws-sigv4 = "aws:amz:us-east-1:s3"' \
  fail silent show-error 'retry = 3' > "$memory/curl"

while read -r size name; do
  url="http://127.0.0.1:8333/proteofm/$name"
  if [ "$1" = read ]; then
    curl --config "$memory/curl" --output "$memory/object" "$url" < /dev/null \
      || { echo "The stored file $name cannot be read." >&2; exit 1; }
  else
    dd bs="$size" count=1 iflag=fullblock of="$memory/object" 2> /dev/null
  fi
  if [ "$(wc -c < "$memory/object")" -ne "$size" ]; then
    echo "The stored file $name has another size." >&2
    exit 1
  fi
  printf '%s %s\n' "$size" "$name"
  if [ "$1" = read ]; then
    cat "$memory/object"
  else
    curl --config "$memory/curl" --upload-file "$memory/object" "$url" < /dev/null \
      || { echo "The file $name cannot be stored." >&2; exit 1; }
  fi
done
