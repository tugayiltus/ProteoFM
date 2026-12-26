#!/bin/sh
# Runs in a container beside the storage, never by hand. See tools/recovery-common.sh.
#   read    takes lines "<size> <name>" and writes for each one the same line and the content of the file
#   write   takes that stream and stores the files. It writes the line of each stored file
# One file at a time lies in the memory of the container, never on a disk.
set -eu

access() { sed -n "s/.*\"$1\":\"\([^\"]*\)\".*/\1/p" /run/secrets/storage; }
umask 077
printf '%s\n' "user = \"$(access accessKey):$(access secretKey)\"" 'aws-sigv4 = "aws:amz:us-east-1:s3"' \
  fail silent show-error 'retry = 3' > /dev/shm/curl

while read -r size name; do
  url="http://storage:8333/proteofm/$name"
  if [ "$1" = read ]; then
    curl --config /dev/shm/curl --output /dev/shm/object "$url" < /dev/null \
      || { echo "The stored file $name cannot be read." >&2; exit 1; }
  else
    dd bs="$size" count=1 iflag=fullblock of=/dev/shm/object 2> /dev/null
  fi
  if [ "$(wc -c < /dev/shm/object)" -ne "$size" ]; then
    echo "The stored file $name has another size." >&2
    exit 1
  fi
  printf '%s %s\n' "$size" "$name"
  if [ "$1" = read ]; then
    cat /dev/shm/object
  else
    curl --config /dev/shm/curl --upload-file /dev/shm/object "$url" < /dev/null \
      || { echo "The file $name cannot be stored." >&2; exit 1; }
  fi
done
