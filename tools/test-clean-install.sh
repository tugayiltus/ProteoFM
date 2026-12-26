#!/usr/bin/env bash
# Installs the last commit twice from nothing, each time in a fresh copy of the repository with an empty database, and
# uses only commands that README.md names. The second time proves that nothing from the first one was needed.
# Each installation ends with tools/test-deployment.sh. WITHOUT_DEPLOYMENT_TEST=1 leaves that out: tools/verify.sh runs it
# as a part of its own, on the same commit.
set -euo pipefail
cd "$(dirname "${BASH_SOURCE[0]}")/.."

repository="$PWD"
copy="$repository/artifacts/clean-install"
url=https://localhost:8443
new_tenant=(create-tenant --slug north --name "North" --facility-code HQ --facility-name "Head office"
  --admin-email ada@example.com --admin-name "Ada")

project="$(sed -n 's/^COMPOSE_PROJECT_NAME=//p' deploy/example.env)"
if [[ -n "$(docker volume ls --quiet --filter "label=com.docker.compose.project=$project")" ]]; then
  echo "An installation named $project has data on this machine. This test must start without one." >&2
  exit 1
fi

remove() {
  # Only the copy made here. Its installation did not exist before, as checked above.
  if [[ -f "$copy/deploy/.secrets/settings.env" ]]; then
    "$copy/tools/server.sh" compose down --volumes --remove-orphans > /dev/null 2>&1
  fi
  rm -rf "$copy"
}
finish() {
  local result=$?
  cd "$repository"
  remove
  exit "$result"
}
trap finish EXIT

# Shows the output of a command only when it fails.
run() {
  if ! "$@" > "$copy/run.log" 2>&1; then
    echo "FAILED  $*" >&2
    tail -n 20 "$copy/run.log" >&2
    return 1
  fi
}
step() { echo "ok      $1"; }
call() { curl --silent --show-error --fail --max-time 20 --cacert "$copy/authority.crt" "$@"; }

sign_in() { # <organization> <email> <password>
  local jar="$copy/$1.cookies" token
  token="$(call --cookie-jar "$jar" "$url/api/v1/antiforgery" | python3 -c 'import json,sys; print(json.load(sys.stdin)["token"])')"
  python3 -c 'import json,sys; print(json.dumps(dict(zip(("organization", "email", "password"), sys.stdin.read().split("\n")), code=None, recoveryCode=None)))' \
    <<< "$1"$'\n'"$2"$'\n'"$3" \
    | call --cookie "$jar" --cookie-jar "$jar" --header "X-CSRF-TOKEN: $token" --json @- "$url/api/v1/auth/local/sign-in"
}
name_of() { # <organization>
  call --cookie "$copy/$1.cookies" "$url/api/v1/me" \
    | python3 -c 'import json,sys; print(json.load(sys.stdin)["organization"]["slug"])'
}

install() {
  local password demo_password organization
  git clone --quiet --no-local "$repository" "$copy"
  cd "$copy"

  run tools/build.sh
  step "tools/build.sh"
  run tools/server.sh start
  tools/server.sh certificate > authority.crt
  call --output /dev/null "$url/"
  step "tools/server.sh start"
  run tools/server.sh migrator migrate
  step "tools/server.sh migrator migrate"

  run tools/server.sh demo
  demo_password="$(cat deploy/.secrets/demo_password)"
  password="$(openssl rand -hex 16)"
  run tools/server.sh migrator "${new_tenant[@]}" <<< "$password"
  sign_in demo-north admin@demo-north.test "$demo_password"
  sign_in demo-south admin@demo-south.test "$demo_password"
  sign_in north ada@example.com "$password"
  for organization in demo-north demo-south north; do
    test "$(name_of "$organization")" = "$organization"
  done
  step "three organizations, each administrator in the own one"

  run tools/server.sh restart
  test "$(name_of north)" = north
  step "tools/server.sh restart keeps data and sessions"
  run tools/server.sh stop
  if curl --silent --insecure --output /dev/null "$url/"; then echo "It still answers after the stop." >&2; return 1; fi
  step "tools/server.sh stop"

  if [[ "${WITHOUT_DEPLOYMENT_TEST:-0}" == 1 ]]; then
    echo "left    tools/test-deployment.sh, which the part deployment of tools/verify.sh runs"
  else
    tools/test-deployment.sh
  fi
  cd "$repository"
}

for round in 1 2; do
  echo "# Installation $round, commit $(git rev-parse --short HEAD)"
  remove
  install
done
echo "Two clean installations work."
