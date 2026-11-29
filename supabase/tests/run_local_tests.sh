#!/usr/bin/env bash
# Runs the Sweet Rewards redeem tests on a throwaway local PostgreSQL database (PostgreSQL 14+).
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

psql -d postgres -v ON_ERROR_STOP=1 -q -c "drop database if exists \"$DB\"" -c "create database \"$DB\""
trap 'psql -d postgres -q -c "drop database if exists \"$DB\"" >/dev/null 2>&1 || true' EXIT

run() { psql -d "$DB" -v ON_ERROR_STOP=1 -q "$@"; }

run -f "$HERE/00_supabase_stub.sql"
run -f "$ROOT/supabase/schema.sql" >/dev/null
run -f "$ROOT/supabase/migrations/20261129032253_secure_order_rooms_rls_and_rpc.sql" >/dev/null
run -f "$ROOT/supabase/migrations/20261128_sweet_rewards_redeem_rpc.sql"
# Applying twice must be harmless.
run -f "$ROOT/supabase/migrations/20261128_sweet_rewards_redeem_rpc.sql"

run -f "$HERE/10_redeem_reward_test.sql"
DB="$DB" bash "$HERE/20_concurrency_test.sh"
echo "ALL LOCAL REWARD TESTS PASSED"
