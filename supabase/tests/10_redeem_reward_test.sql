-- Local PostgreSQL tests for public.redeem_reward and the reward_* security baseline.
-- Run via run_local_tests.sh. Everything runs inside one transaction that is rolled back at the end.
\set ON_ERROR_STOP on
\set QUIET on

begin;

create schema t;

create function t.act_as(p_user uuid) returns void language plpgsql as $$
begin
    perform set_config('request.jwt.claim.sub', coalesce(p_user::text, ''), true);
    execute 'set local role authenticated';
end $$;

create function t.act_as_anon() returns void language plpgsql as $$
begin
    perform set_config('request.jwt.claim.sub', '', true);
    execute 'set local role anon';
end $$;

create function t.back_to_admin() returns void language plpgsql as $$
begin
    execute 'reset role';
end $$;

create function t.assert_true(p_name text, p_ok boolean) returns void language plpgsql as $$
begin
    if p_ok then
        raise notice 'PASS  %', p_name;
    else
        raise exception 'FAIL  %', p_name;
    end if;
end $$;

-- Runs a statement as the current role and returns the exception message (or 'OK').
create function t.try(p_sql text) returns text language plpgsql as $$
begin
    execute p_sql;
    return 'OK';
exception when others then
    return sqlerrm;
end $$;

create function t.affected(p_sql text) returns bigint language plpgsql as $$
declare n bigint;
begin
    execute p_sql;
    get diagnostics n = row_count;
    return n;
end $$;

grant usage on schema t to anon, authenticated;
grant execute on all functions in schema t to anon, authenticated;

-- Fixtures (as superuser) -------------------------------------------------------------------
insert into auth.users (id, email) values
    ('aaaaaaaa-0000-0000-0000-000000000001', 'a@test.local'),
    ('bbbbbbbb-0000-0000-0000-000000000002', 'b@test.local'),
    ('cccccccc-0000-0000-0000-000000000003', 'staff@test.local');
update public.profiles set role = 'staff' where id = 'cccccccc-0000-0000-0000-000000000003';

insert into public.reward_catalog (id, title, points_cost, is_available, stock_qty) values
    ('10000000-0000-0000-0000-000000000001', 'Cheap', 100, true, 5),
    ('10000000-0000-0000-0000-000000000002', 'Expensive', 500, true, 5),
    ('10000000-0000-0000-0000-000000000003', 'LastOne', 50, true, 1),
    ('10000000-0000-0000-0000-000000000004', 'Unlimited', 10, true, null),
    ('10000000-0000-0000-0000-000000000005', 'Disabled', 10, false, 5),
    ('10000000-0000-0000-0000-000000000006', 'Empty', 10, true, 0),
    ('10000000-0000-0000-0000-000000000007', 'FORCE_FAIL', 10, true, 5);

insert into public.reward_transactions (user_id, tx_type, points_delta, description) values
    ('aaaaaaaa-0000-0000-0000-000000000001', 'earn', 300, 'fixture earn'),
    ('bbbbbbbb-0000-0000-0000-000000000002', 'earn', 1000, 'fixture earn');

-- Forces a failure at the ledger insert, after the stock decrement, to prove the rollback.
create function t.fail_on_marker() returns trigger language plpgsql as $$
begin
    if new.description like '%FORCE_FAIL%' then
        raise exception 'forced_failure';
    end if;
    return new;
end $$;
create trigger trg_force_fail before insert on public.reward_transactions
    for each row execute function t.fail_on_marker();

-- 1. Sufficient balance ---------------------------------------------------------------------
select t.act_as('aaaaaaaa-0000-0000-0000-000000000001');
create temp table r1 as
    select * from public.redeem_reward('10000000-0000-0000-0000-000000000001', '90000000-0000-0000-0000-000000000001');
select t.assert_true('sufficient: balance_after is 200', (select balance_after = 200 from r1));
select t.assert_true('sufficient: points_spent is 100', (select points_spent = 100 from r1));
select t.assert_true('sufficient: stock_after is 4', (select stock_after = 4 from r1));
select t.assert_true('sufficient: not flagged as already processed', (select not already_processed from r1));
select t.back_to_admin();
select t.assert_true('sufficient: stock is 4 in catalog', (select stock_qty = 4 from public.reward_catalog where title = 'Cheap'));
select t.assert_true('sufficient: exactly one redeem row with -100',
    (select count(*) = 1 and min(points_delta) = -100 from public.reward_transactions
      where user_id = 'aaaaaaaa-0000-0000-0000-000000000001' and tx_type = 'redeem'));

-- 2. Insufficient balance -------------------------------------------------------------------
select t.act_as('aaaaaaaa-0000-0000-0000-000000000001');
select t.assert_true('insufficient: rejected',
    t.try($q$select * from public.redeem_reward('10000000-0000-0000-0000-000000000002', '90000000-0000-0000-0000-000000000002')$q$) = 'insufficient_points');
select t.back_to_admin();
select t.assert_true('insufficient: stock untouched', (select stock_qty = 5 from public.reward_catalog where title = 'Expensive'));
select t.assert_true('insufficient: ledger untouched',
    (select count(*) = 2 from public.reward_transactions where user_id = 'aaaaaaaa-0000-0000-0000-000000000001'));

-- 3. Out of stock, unavailable, unknown reward ----------------------------------------------
select t.act_as('aaaaaaaa-0000-0000-0000-000000000001');
select t.assert_true('stock empty: rejected',
    t.try($q$select * from public.redeem_reward('10000000-0000-0000-0000-000000000006', '90000000-0000-0000-0000-000000000003')$q$) = 'out_of_stock');
select t.assert_true('disabled reward: rejected',
    t.try($q$select * from public.redeem_reward('10000000-0000-0000-0000-000000000005', '90000000-0000-0000-0000-000000000004')$q$) = 'reward_unavailable');
select t.assert_true('unknown reward: rejected',
    t.try($q$select * from public.redeem_reward('10000000-0000-0000-0000-0000000000ff', '90000000-0000-0000-0000-000000000005')$q$) = 'reward_not_found');
select t.assert_true('null request id: rejected',
    t.try($q$select * from public.redeem_reward('10000000-0000-0000-0000-000000000001', null)$q$) = 'invalid_request');

-- 4. Retry of the same request --------------------------------------------------------------
create temp table r4 as
    select * from public.redeem_reward('10000000-0000-0000-0000-000000000001', '90000000-0000-0000-0000-000000000001');
select t.assert_true('retry: flagged as already processed', (select already_processed from r4));
select t.assert_true('retry: same transaction id', (select r4.transaction_id = r1.transaction_id from r4, r1));
select t.assert_true('retry: balance unchanged', (select balance_after = 200 from r4));
select t.assert_true('retry: same request id reused for another reward is rejected',
    t.try($q$select * from public.redeem_reward('10000000-0000-0000-0000-000000000004', '90000000-0000-0000-0000-000000000001')$q$) = 'invalid_request');
select t.back_to_admin();
select t.assert_true('retry: stock still 4', (select stock_qty = 4 from public.reward_catalog where title = 'Cheap'));
select t.assert_true('retry: still one redeem row',
    (select count(*) = 1 from public.reward_transactions
      where user_id = 'aaaaaaaa-0000-0000-0000-000000000001' and tx_type = 'redeem'));

-- 5. Authentication -------------------------------------------------------------------------
select t.act_as_anon();
select t.assert_true('anon: cannot execute redeem_reward',
    t.try($q$select * from public.redeem_reward('10000000-0000-0000-0000-000000000001', '90000000-0000-0000-0000-000000000006')$q$) like 'permission denied%');
select t.back_to_admin();
select t.act_as(null);
select t.assert_true('authenticated without a user id: rejected',
    t.try($q$select * from public.redeem_reward('10000000-0000-0000-0000-000000000001', '90000000-0000-0000-0000-000000000007')$q$) = 'not_authenticated');
select t.back_to_admin();

-- 6. Account isolation ----------------------------------------------------------------------
select t.act_as('bbbbbbbb-0000-0000-0000-000000000002');
select t.assert_true('isolation: B cannot read A transactions',
    (select count(*) = 0 from public.reward_transactions where user_id = 'aaaaaaaa-0000-0000-0000-000000000001'));
select t.assert_true('isolation: B sees only own rows',
    (select count(*) = count(*) filter (where user_id = 'bbbbbbbb-0000-0000-0000-000000000002') and count(*) > 0
       from public.reward_transactions));
create temp table r6 as
    select * from public.redeem_reward('10000000-0000-0000-0000-000000000001', '90000000-0000-0000-0000-000000000001');
select t.assert_true('isolation: reusing A request id charges B own ledger only', (select balance_after = 900 and not already_processed from r6));
select t.back_to_admin();
select t.assert_true('isolation: A balance unchanged after B redeem',
    (select sum(points_delta) = 200 from public.reward_transactions where user_id = 'aaaaaaaa-0000-0000-0000-000000000001'));

-- 7. No direct writes -----------------------------------------------------------------------
select t.act_as('aaaaaaaa-0000-0000-0000-000000000001');
select t.assert_true('direct INSERT into ledger is denied',
    t.try($q$insert into public.reward_transactions (user_id, tx_type, points_delta, description)
             values ('aaaaaaaa-0000-0000-0000-000000000001', 'earn', 9999, 'cheat')$q$) like 'permission denied%');
select t.assert_true('direct UPDATE of ledger is denied',
    t.try($q$update public.reward_transactions set points_delta = 9999$q$) like 'permission denied%');
select t.assert_true('direct DELETE of ledger is denied',
    t.try($q$delete from public.reward_transactions$q$) like 'permission denied%');
select t.assert_true('customer UPDATE of catalog is blocked by RLS (0 rows changed)',
    t.affected('update public.reward_catalog set stock_qty = 999') = 0);
select t.assert_true('customer INSERT into catalog is rejected by RLS',
    t.try($q$insert into public.reward_catalog (title, points_cost) values ('free', 1)$q$) like '%row-level security%');
select t.back_to_admin();
select t.assert_true('catalog stock unchanged by customer attempt',
    (select stock_qty = 5 from public.reward_catalog where title = 'Expensive'));

-- 8. Staff reads all rows (baseline) but still redeems only for itself -----------------------
select t.act_as('cccccccc-0000-0000-0000-000000000003');
select t.assert_true('staff: no points means insufficient_points on own account',
    t.try($q$select * from public.redeem_reward('10000000-0000-0000-0000-000000000001', '90000000-0000-0000-0000-000000000008')$q$) = 'insufficient_points');
select t.back_to_admin();

-- 9. Last unit of stock ---------------------------------------------------------------------
select t.act_as('aaaaaaaa-0000-0000-0000-000000000001');
create temp table r9 as
    select * from public.redeem_reward('10000000-0000-0000-0000-000000000003', '90000000-0000-0000-0000-000000000009');
select t.assert_true('last unit: first redeem succeeds with stock_after 0', (select stock_after = 0 from r9));
select t.act_as('bbbbbbbb-0000-0000-0000-000000000002');
select t.assert_true('last unit: second account gets out_of_stock',
    t.try($q$select * from public.redeem_reward('10000000-0000-0000-0000-000000000003', '90000000-0000-0000-0000-00000000000a')$q$) = 'out_of_stock');
select t.back_to_admin();

-- 10. Unlimited stock (stock_qty is null) ---------------------------------------------------
select t.act_as('bbbbbbbb-0000-0000-0000-000000000002');
create temp table r10 as
    select * from public.redeem_reward('10000000-0000-0000-0000-000000000004', '90000000-0000-0000-0000-00000000000b');
select t.assert_true('untracked stock: succeeds and stock_after is null', (select stock_after is null and points_spent = 10 from r10));
select t.back_to_admin();
select t.assert_true('untracked stock: catalog stock stays null',
    (select stock_qty is null from public.reward_catalog where title = 'Unlimited'));

-- 11. Rollback when the ledger insert fails after the stock decrement ------------------------
select t.act_as('bbbbbbbb-0000-0000-0000-000000000002');
select t.assert_true('rollback: forced ledger failure surfaces',
    t.try($q$select * from public.redeem_reward('10000000-0000-0000-0000-000000000007', '90000000-0000-0000-0000-00000000000c')$q$) = 'forced_failure');
select t.back_to_admin();
select t.assert_true('rollback: stock restored to 5', (select stock_qty = 5 from public.reward_catalog where title = 'FORCE_FAIL'));
select t.assert_true('rollback: no ledger row written',
    (select count(*) = 0 from public.reward_transactions where description like '%FORCE_FAIL%'));

-- 12. Ledger invariant: balance is never negative for any fixture account ----------------------
select t.assert_true('invariant: no fixture account has a negative balance',
    (select coalesce(min(s), 0) >= 0 from (select sum(points_delta) s from public.reward_transactions group by user_id) q));

rollback;
\echo All redeem_reward tests passed.
