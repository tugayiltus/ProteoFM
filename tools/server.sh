#!/usr/bin/env bash
# Runs ProteoFM in containers on this machine.
#
#   tools/server.sh setup              write settings and generate secrets, once
#   tools/server.sh build              build the images
#   tools/server.sh start              set up, build and start; waits until everything is ready
#   tools/server.sh stop               stop; the data stays
#   tools/server.sh restart            stop and start without building
#   tools/server.sh migrator <args>    for example: migrator create-tenant --slug demo ... (asks for the password)
#   tools/server.sh demo               add two invented organizations to a running installation
#   tools/server.sh outbound on|off    let mail and identity traffic out, or hold it back (after a restore it is off)
#   tools/server.sh certificate        print the certificate authority of a "localhost" installation
#   tools/server.sh compose <args>     any other Docker Compose command, such as "compose logs api"
#
# PROTEOFM_STATE chooses another folder for settings and secrets, and with it another installation.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

STATE="${PROTEOFM_STATE:-$PWD/deploy/.secrets}"
export STATE
settings="$STATE/settings.env"
bucket=proteofm

setting() {
  sed -n "s/^$1=//p" "$settings" | tail -n 1
}

compose() {
  if [[ ! -f "$settings" ]]; then
    echo "No settings in $STATE. Run: tools/server.sh setup" >&2
    return 1
  fi
  # A browser applies this header to every port of the name, so "localhost" would break other projects.
  local hsts=31536000 certificates=""
  if [[ "$(setting PROTEOFM_DOMAIN)" == localhost ]]; then hsts=0; fi
  if compgen -G "$STATE/certificates/*.pem" > /dev/null; then certificates=/certificates; fi
  HSTS_MAX_AGE="$hsts" DIRECTORY_CERTIFICATES="$certificates" \
    docker compose --file deploy/compose.yaml --env-file "$settings" "$@"
}

# Every build leaves the images of its steps behind, without a name. The next build reuses some of them as its cache.
# Those it no longer uses would fill the disk, so they go. Only images that an earlier build here wrote down are
# removed, and never one that has a name or belongs to a container. BuildKit prints no such ids and cleans up by itself.
build() {
  local log list=artifacts/images.txt id stale removed=1
  mkdir -p artifacts
  touch "$list"
  log="$(mktemp)"
  if ! compose build 2>&1 | tee "$log"; then
    sed -nE 's/^ ---> ([0-9a-f]{12})$/\1/p' "$log" >> "$list"
    rm -f "$log"
    return 1
  fi
  sed -nE 's/^ ---> ([0-9a-f]{12})$/\1/p' "$log" | sort -u > "$list.new"
  rm -f "$log"

  stale="$(sort -u "$list" | comm -23 - "$list.new")"
  # An image goes only after those built on it, so the list is walked until nothing more can be removed.
  while [[ "$removed" == 1 ]]; do
    removed=0
    for id in $stale; do
      if [[ "$(docker image inspect --format '{{len .RepoTags}}' "$id" 2> /dev/null)" == 0 ]] \
        && docker image rm "$id" > /dev/null 2>&1; then
        removed=1
      fi
    done
  done
  # What is still there is in use and gets another chance after the next build.
  for id in $stale; do
    if docker image inspect "$id" > /dev/null 2>&1; then echo "$id" >> "$list.new"; fi
  done
  mv "$list.new" "$list"
}

write_secret() {
  # The containers read these files as other users. The folder around them is closed to everybody else.
  if [[ ! -f "$STATE/$1" ]]; then
    printf '%s\n' "$2" > "$STATE/$1.new"
    chmod 444 "$STATE/$1.new"
    mv "$STATE/$1.new" "$STATE/$1"
  fi
}

setup() {
  mkdir -p "$STATE/certificates"
  chmod 700 "$STATE"
  # The API reads this folder as another user, also when a restore made it with a closed umask.
  chmod 755 "$STATE/certificates"
  if [[ ! -f "$settings" ]]; then
    (umask 077 && cp deploy/example.env "$settings")
    echo "Settings: $settings"
  fi

  # New passwords would not open an existing database.
  local project
  project="$(setting COMPOSE_PROJECT_NAME)"
  if [[ ! -f "$STATE/database_admin" ]] && docker volume inspect "${project}_database" > /dev/null 2>&1; then
    echo "The database volume ${project}_database exists, but its passwords are not in $STATE." >&2
    echo "Restore them, or choose another COMPOSE_PROJECT_NAME in $settings." >&2
    return 1
  fi

  local role
  for role in admin owner api worker; do
    write_secret "database_$role" "$(openssl rand -hex 32)"
  done
  local actions="\"Read:$bucket\",\"Write:$bucket\",\"List:$bucket\",\"Tagging:$bucket\""
  local credentials
  credentials="{\"accessKey\":\"$(openssl rand -hex 10)\",\"secretKey\":\"$(openssl rand -hex 32)\"}"
  write_secret storage \
    "{\"identities\":[{\"name\":\"proteofm\",\"credentials\":[$credentials],\"actions\":[$actions]}]}"

  # The keys of sessions, links and stored secrets are encrypted with this certificate. Without the file nobody can
  # open them again. Nobody checks its dates or its name.
  if [[ ! -f "$STATE/key_ring" ]]; then
    local ring
    ring="$(openssl req -x509 -newkey rsa:3072 -nodes -days 3650 -subj /CN=proteofm-keys -keyout - 2> /dev/null)"
    write_secret key_ring "$ring"
  fi

  # The parts of the storage know each other by this certificate. It never leaves the container, so it is its own
  # authority and lasts ten years.
  if [[ ! -f "$STATE/storage_certificate" ]]; then
    local pair
    pair="$(openssl req -x509 -newkey rsa:3072 -nodes -days 3650 -subj /CN=proteofm-storage -keyout - 2> /dev/null)"
    # A key without its certificate is left over from an interrupted setup.
    rm -f "$STATE/storage_key"
    write_secret storage_key "$(sed -n '/BEGIN PRIVATE KEY/,/END PRIVATE KEY/p' <<< "$pair")"
    write_secret storage_certificate "$(sed -n '/BEGIN CERTIFICATE/,/END CERTIFICATE/p' <<< "$pair")"
  fi
}

# Another program or project must not lose its ports or containers to this one.
check_collisions() {
  if [[ -n "$(compose ps --quiet)" ]]; then return; fi
  local project port status=0
  project="$(setting COMPOSE_PROJECT_NAME)"
  if [[ -n "$(docker ps --all --quiet --filter "label=com.docker.compose.project=$project")" ]]; then
    echo "Stopped containers of the project $project exist. Check them with: docker ps --all" >&2
    status=1
  fi
  for port in "$(setting PROTEOFM_HTTP_PORT)" "$(setting PROTEOFM_HTTPS_PORT)" "$(setting PROTEOFM_MAIL_PORT)"; do
    if [[ -n "$port" ]] && nc -z 127.0.0.1 "$port" 2> /dev/null; then
      echo "Port $port is in use." >&2
      status=1
    fi
  done
  return "$status"
}

up() {
  check_collisions
  if compgen -G "$STATE/certificates/*.pem" > /dev/null; then
    docker run --rm --user 0 --network none --volume "$STATE/certificates:/certificates" --entrypoint openssl \
      proteofm/api rehash /certificates
  fi
  # The scanner loads its signatures for a minute or more.
  compose up --detach --wait --wait-timeout 300
  create_bucket
  echo "ProteoFM is ready: https://$(setting PROTEOFM_DOMAIN):$(setting PROTEOFM_HTTPS_PORT)"
}

create_bucket() {
  if ! echo "s3.bucket.list" | compose exec -T storage weed shell -master 127.0.0.1:9333 2> /dev/null \
    | grep -q "^ *${bucket}[[:space:]]"; then
    echo "s3.bucket.create -name $bucket" | compose exec -T storage weed shell -master 127.0.0.1:9333 > /dev/null
  fi
}

# An installation that was restored from a backup starts with Outbound__Paused=true (ADR-0033). Its waiting mail may
# have been sent by the original since, so it goes to the dead letters: "migrator dead-letters --all" lists it, and
# "migrator retry-dead-letters --all" sends it. With --send-waiting it is sent at once.
outbound() {
  local paused
  case "$*" in
    off) paused=true ;;
    on | "on --send-waiting") paused=false ;;
    *)
      echo "Usage: tools/server.sh outbound off | on [--send-waiting]" >&2
      return 2
      ;;
  esac
  compose stop worker
  if [[ "$*" == on && "$(setting Outbound__Paused)" == true ]]; then
    compose run --rm --no-TTY migrate set-aside-mail --all
  fi
  pause_outbound "$paused"
  compose up --detach --wait --wait-timeout 300 api worker
}

pause_outbound() { # true|false
  (umask 077 && { awk '!/^Outbound__Paused=/' "$settings"; echo "Outbound__Paused=$1"; } > "$settings.new")
  mv "$settings.new" "$settings"
}

demo() {
  write_secret demo_password "$(openssl rand -hex 16)"
  local side
  for side in north south; do
    compose run --rm --no-TTY migrate create-tenant --slug "demo-$side" --name "Demo ${side}" --facility-code HQ \
      --facility-name "Main building" --admin-email "admin@demo-$side.test" --admin-name "Demo Administrator" \
      < "$STATE/demo_password"
    echo "  Organization: demo-$side, email address: admin@demo-$side.test"
  done
  echo "The password of both is in $STATE/demo_password"
}

command="${1:-}"
shift || true
case "$command" in
  setup) setup ;;
  build)
    setup
    build
    ;;
  start)
    setup
    build
    up
    ;;
  stop) compose down ;;
  restart)
    compose down
    up
    ;;
  migrator)
    if [[ "${1:-}" == create-tenant && -t 0 ]]; then
      # Typed without showing it. In a script, send the password on standard input.
      read -rsp "Password of the first administrator: " password
      echo
      printf '%s\n' "$password" | compose run --rm --no-TTY migrate "$@"
    else
      compose run --rm --no-TTY migrate "$@"
    fi
    ;;
  demo) demo ;;
  outbound) outbound "$@" ;;
  prepare-restore)
    # Used by tools/restore.sh: an empty database and an empty storage, and nothing that could send or serve.
    check_collisions
    pause_outbound true
    compose up --detach --wait --wait-timeout 300 database storage
    create_bucket
    ;;
  certificate) compose exec -T gateway cat /data/caddy/pki/authorities/local/root.crt ;;
  compose) compose "$@" ;;
  *)
    sed -n '2,15s/^# \{0,1\}//p' "$0" >&2
    exit 2
    ;;
esac
