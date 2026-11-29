#!/usr/bin/env bash
# Runs the CuppaClub local PostgreSQL test suite on a throwaway database (PostgreSQL 14+).
# Usage: PGHOST=localhost PGUSER=postgres PGPASSWORD=... ./run_local_tests.sh
# The database is created and dropped by this script. Never point it at a Supabase project.
set -euo pipefail

DB="${SWEET_REWARDS_TEST_DB:-cuppaclub_rewards_test}"
HERE="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
ROOT="$(cd "$HERE/../.." && pwd)"

case "${PGHOST:-localhost}" in
  localhost|127.0.0.1|::1|/*) ;;
  *) echo "Refusing to run against non-local host: ${PGHOST}" >&2; exit 1 ;;
esac

if command -v cygpath >/dev/null 2>&1; then
  native_path() { cygpath -m "$1"; }
else
  native_path() { printf '%s' "$1"; }
fi

psql -d postgres -v ON_ERROR_STOP=1 -q -c "drop database if exists \"$DB\"" -c "create database \"$DB\""
trap 'psql -d postgres -q -c "drop database if exists \"$DB\"" >/dev/null 2>&1 || true' EXIT

run() { psql -d "$DB" -v ON_ERROR_STOP=1 -q "$@"; }

run_migration() {
  local sql_file
  sql_file="$(native_path "$1")"
  PGOPTIONS="${PGOPTIONS:+${PGOPTIONS} }-c client_min_messages=warning" \
    psql -d "$DB" -v ON_ERROR_STOP=1 -q -f "$sql_file" >/dev/null
}

ALL_MIGRATIONS=()
while IFS= read -r mig; do
  [ -n "$mig" ] && ALL_MIGRATIONS+=("$mig")
done < <(LC_ALL=C printf '%s\n' "$ROOT/supabase/migrations"/*.sql | LC_ALL=C sort)

if [ "${#ALL_MIGRATIONS[@]}" -eq 0 ]; then
  echo "No migrations found in $ROOT/supabase/migrations" >&2
  exit 1
fi

REDEEM_MIGRATION_NAME="20261129181000_sweet_rewards_earn_redeem_reversal.sql"
PRE_REDEEM_MIGRATIONS=()
POST_REDEEM_MIGRATIONS=()
seen_redeem=0

for mig in "${ALL_MIGRATIONS[@]}"; do
  if [ "$seen_redeem" -eq 0 ]; then
    PRE_REDEEM_MIGRATIONS+=("$mig")
    if [ "$(basename "$mig")" = "$REDEEM_MIGRATION_NAME" ]; then
      seen_redeem=1
    fi
  else
    POST_REDEEM_MIGRATIONS+=("$mig")
  fi
done

if [ "$seen_redeem" -ne 1 ]; then
  echo "Missing expected migration: $REDEEM_MIGRATION_NAME" >&2
  exit 1
fi

echo "==> Applying stub and base schema"
run_migration "$HERE/00_supabase_stub.sql"
run_migration "$ROOT/supabase/schema.sql"

echo "==> Applying migrations chronologically through $REDEEM_MIGRATION_NAME"
for mig in "${PRE_REDEEM_MIGRATIONS[@]}"; do
  run_migration "$mig"
done
# Applying the earn/redeem/reversal migration twice must be idempotent.
run_migration "$ROOT/supabase/migrations/$REDEEM_MIGRATION_NAME"

echo "==> Running redeem_reward unit and concurrency tests"
run -f "$(native_path "$HERE/10_redeem_reward_test.sql")"
DB="$DB" bash "$HERE/20_concurrency_test.sh"

echo "==> Applying remaining active migrations"
for mig in "${POST_REDEEM_MIGRATIONS[@]}"; do
  run_migration "$mig"
done

echo "==> Re-applying full sorted migration chain for idempotency"
for mig in "${ALL_MIGRATIONS[@]}"; do
  run_migration "$mig"
done

echo "==> Asserting redeem_reward EXECUTE privileges are revoked from clients"
run -c "do \$\$
begin
    if has_function_privilege('public', 'public.redeem_reward(uuid, uuid)', 'EXECUTE') <> false
       or has_function_privilege('anon', 'public.redeem_reward(uuid, uuid)', 'EXECUTE') <> false
       or has_function_privilege('authenticated', 'public.redeem_reward(uuid, uuid)', 'EXECUTE') <> false then
        raise exception 'FAIL  redeem_reward EXECUTE privilege must be false for PUBLIC, anon, and authenticated';
    end if;
    raise notice 'PASS  redeem_reward EXECUTE privilege is false for PUBLIC, anon, and authenticated';
end \$\$;"

echo "==> Running rollback verification suites"
run -f "$(native_path "$HERE/verify_feature_completion_rollback.sql")"
run -f "$(native_path "$HERE/verify_private_checkout_and_room_management_rollback.sql")"

echo "ALL LOCAL TESTS PASSED"
