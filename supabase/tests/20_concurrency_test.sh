#!/usr/bin/env bash
# Concurrency and idempotency checks that need real parallel sessions.
# Expects DB to be a database that already contains schema.sql plus the redeem migration.
set -euo pipefail

: "${DB:?DB is required}"
q() { psql -d "$DB" -v ON_ERROR_STOP=1 -tA -q "$@"; }
fail() { echo "FAIL  $1" >&2; exit 1; }
pass() { echo "PASS  $1"; }

U1='dddddddd-0000-0000-0000-000000000001'
U2='dddddddd-0000-0000-0000-000000000002'
U3='dddddddd-0000-0000-0000-000000000003'
R1='20000000-0000-0000-0000-000000000001'
R2='20000000-0000-0000-0000-000000000002'
R3='20000000-0000-0000-0000-000000000003'

q <<SQL
insert into auth.users (id, email) values ('$U1','c1@test.local'),('$U2','c2@test.local'),('$U3','c3@test.local');
insert into public.reward_catalog (id, title, points_cost, stock_qty) values
  ('$R1','Race stock', 100, 1),
  ('$R2','Race balance', 100, 100),
  ('$R3','Same request', 100, 100);
insert into public.reward_transactions (user_id, tx_type, points_delta, description) values
  ('$U1','earn',1000,'fixture'),('$U2','earn',250,'fixture'),('$U3','earn',1000,'fixture');
SQL

redeem() { # user reward request
  psql -d "$DB" -v ON_ERROR_STOP=1 -tA -q <<SQL >/dev/null 2>&1
begin;
set local role authenticated;
select set_config('request.jwt.claim.sub', '$1', true);
select * from public.redeem_reward('$2', '$3');
commit;
SQL
}

count_ok() { # run N parallel jobs; set $ok to number that exited 0 (must run in current shell, not $(...))
  ok=0
  local pid
  for pid in "$@"; do wait "$pid" && ok=$((ok+1)) || true; done
}

# A. Eight accounts-worth of requests from one user racing for the last unit of stock.
pids=()
for i in $(seq 1 8); do
  redeem "$U1" "$R1" "$(printf '30000000-0000-0000-0000-%012d' "$i")" & pids+=($!)
done
count_ok "${pids[@]}"
[ "$ok" = "1" ] || fail "stock race: expected 1 success, got $ok"
[ "$(q -c "select stock_qty from public.reward_catalog where id='$R1'")" = "0" ] || fail "stock race: stock must be 0"
[ "$(q -c "select count(*) from public.reward_transactions where user_id='$U1' and tx_type='redeem'")" = "1" ] || fail "stock race: expected 1 ledger row"
pass "two or more concurrent requests cannot take the same last unit of stock"

# B. Balance race: 250 points, cost 100, plenty of stock, 8 parallel requests -> exactly 2 succeed.
pids=()
for i in $(seq 1 8); do
  redeem "$U2" "$R2" "$(printf '40000000-0000-0000-0000-%012d' "$i")" & pids+=($!)
done
count_ok "${pids[@]}"
[ "$ok" = "2" ] || fail "balance race: expected 2 successes, got $ok"
[ "$(q -c "select sum(points_delta) from public.reward_transactions where user_id='$U2'")" = "50" ] || fail "balance race: balance must be 50"
[ "$(q -c "select stock_qty from public.reward_catalog where id='$R2'")" = "98" ] || fail "balance race: stock must be 98"
pass "concurrent requests never spend more points than the balance"

# C. Same request id sent 8 times in parallel -> every call succeeds, only one ledger row.
pids=()
for i in $(seq 1 8); do
  redeem "$U3" "$R3" '50000000-0000-0000-0000-000000000001' & pids+=($!)
done
count_ok "${pids[@]}"
[ "$ok" = "8" ] || fail "idempotency: expected all 8 calls to succeed, got $ok"
[ "$(q -c "select count(*) from public.reward_transactions where user_id='$U3' and tx_type='redeem'")" = "1" ] || fail "idempotency: expected exactly 1 ledger row"
[ "$(q -c "select stock_qty from public.reward_catalog where id='$R3'")" = "99" ] || fail "idempotency: stock must be 99"
pass "retrying the same request id (double click) charges once"

echo "Concurrency tests passed."
