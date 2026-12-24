#!/bin/sh
# Runs once, as the PostgreSQL superuser, when the data directory is empty.
# The owner role applies migrations. The runtime roles own nothing and cannot bypass RLS.
set -eu

read_secret() {
  eval "value=\${$1:-}"
  eval "file=\${$1_FILE:-}"
  if [ -z "$value" ] && [ -n "$file" ]; then value="$(cat "$file")"; fi
  if [ -z "$value" ]; then echo "$1 or $1_FILE is required" >&2; exit 1; fi
  printf '%s' "$value"
}

owner_password="$(read_secret PROTEOFM_OWNER_PASSWORD)"
api_password="$(read_secret PROTEOFM_API_PASSWORD)"
worker_password="$(read_secret PROTEOFM_WORKER_PASSWORD)"

psql -v ON_ERROR_STOP=1 --username "$POSTGRES_USER" --dbname postgres \
  -v owner_password="$owner_password" -v api_password="$api_password" -v worker_password="$worker_password" <<'SQL'
CREATE ROLE proteofm_owner LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEROLE PASSWORD :'owner_password';
CREATE ROLE proteofm_api LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEROLE NOCREATEDB PASSWORD :'api_password';
CREATE ROLE proteofm_worker LOGIN NOSUPERUSER NOBYPASSRLS NOCREATEROLE NOCREATEDB PASSWORD :'worker_password';
CREATE DATABASE proteofm OWNER proteofm_owner;
REVOKE ALL ON DATABASE proteofm FROM PUBLIC;
GRANT CONNECT ON DATABASE proteofm TO proteofm_api, proteofm_worker;
SQL
