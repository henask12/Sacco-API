#!/usr/bin/env bash
# Sets up PostgreSQL for local development on Linux/macOS (no Docker).
# Usage:
#   scripts/setup-db.sh                       # prompts for passwords
#   PGHOST=localhost PGPORT=5432 PGUSER=postgres scripts/setup-db.sh
#   SACCO_OWNER_PASSWORD=... SACCO_APP_PASSWORD=... SACCO_SYSTEM_PASSWORD=... scripts/setup-db.sh   # non-interactive
# What it does: creates roles sacco_owner / sacco_app / sacco_system and databases sacco_dev / sacco_test,
# applies schema security to both databases, then runs the RLS isolation test on sacco_test.
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
export PGUSER="${PGUSER:-postgres}"

if ! command -v psql >/dev/null 2>&1; then
  echo "psql not found. Install PostgreSQL 18 and make sure psql is on PATH." >&2
  exit 1
fi

read_secret() {
  local var_name="$1" prompt="$2" value
  value="${!var_name:-}"
  if [[ -z "$value" ]]; then
    read -r -s -p "$prompt: " value; echo
  fi
  if [[ ${#value} -lt 12 ]]; then
    echo "Password for $var_name must be at least 12 characters." >&2
    exit 1
  fi
  printf '%s' "$value"
}

OWNER_PW="$(read_secret SACCO_OWNER_PASSWORD 'Password for sacco_owner (migrations)')"
APP_PW="$(read_secret SACCO_APP_PASSWORD 'Password for sacco_app (application)')"
SYSTEM_PW="$(read_secret SACCO_SYSTEM_PASSWORD 'Password for sacco_system (worker, cross-tenant)')"

PSQL=(psql -X -q -v ON_ERROR_STOP=1)

echo "==> Creating roles and databases"
"${PSQL[@]}" -d postgres -v owner_password="$OWNER_PW" -v app_password="$APP_PW" -v system_password="$SYSTEM_PW" \
  -f "$ROOT/db/setup/00-roles-and-databases.sql"

for db in sacco_dev sacco_test; do
  echo "==> Applying schema security to $db"
  "${PSQL[@]}" -d "$db" -f "$ROOT/db/setup/01-database-security.sql"
done

echo "==> Running RLS isolation test on sacco_test"
"${PSQL[@]}" -d sacco_test -f "$ROOT/db/tests/rls-isolation-test.sql" | tail -n 1

cat <<EOF

Done. Put these connection strings in your user secrets (never in source control):
  Migrations (owner): Host=${PGHOST:-localhost};Port=${PGPORT:-5432};Database=sacco_dev;Username=sacco_owner;Password=<owner password>
  Application (app):  Host=${PGHOST:-localhost};Port=${PGPORT:-5432};Database=sacco_dev;Username=sacco_app;Password=<app password>
  Worker (system):    Host=${PGHOST:-localhost};Port=${PGPORT:-5432};Database=sacco_dev;Username=sacco_system;Password=<system password>
EOF
