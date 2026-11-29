-- Integration test & verification script for Feature Completion Program migrations (20261129180000 & 20261129181000).
-- Executes inside a single BEGIN ... ROLLBACK transaction with lock_timeout and leaves ZERO persistent changes.
\set ON_ERROR_STOP on
\set QUIET on

begin;
set local lock_timeout = '3s';
set local statement_timeout = '15s';

create schema if not exists verify_tmp;

create function verify_tmp.act_as(p_user uuid, p_role text default 'authenticated') returns void language plpgsql as $$
begin
    perform set_config('request.jwt.claim.sub', coalesce(p_user::text, ''), true);
    perform set_config('request.jwt.claims', json_build_object('sub', coalesce(p_user::text, ''), 'role', p_role)::text, true);
    execute format('set local role %I', p_role);
end $$;

create function verify_tmp.assert_true(p_name text, p_ok boolean) returns void language plpgsql as $$
begin
    if p_ok then
        raise notice 'PASS  %', p_name;
    else
        raise exception 'FAIL  %', p_name;
    end if;
end $$;

create function verify_tmp.try_sql(p_sql text) returns text language plpgsql as $$
begin
    execute p_sql;
    return 'OK';
exception when others then
    return sqlerrm;
end $$;

create function verify_tmp.affected_rows(p_sql text) returns bigint language plpgsql as $$
declare n bigint;
begin
    execute p_sql;
    get diagnostics n = row_count;
    return n;
end $$;

grant usage on schema verify_tmp to anon, authenticated;
grant execute on all functions in schema verify_tmp to anon, authenticated;

-- 1. Privilege & FK structure checks
select verify_tmp.assert_true(
    'is_order_ready_for_staff granted to authenticated, denied to anon',
    has_function_privilege('authenticated', 'public.is_order_ready_for_staff(uuid)', 'EXECUTE')
    and not has_function_privilege('anon', 'public.is_order_ready_for_staff(uuid)', 'EXECUTE')
);

select verify_tmp.assert_true(
    'redeem_reward EXECUTE denied to PUBLIC, anon, and authenticated by default',
    not has_function_privilege('public', 'public.redeem_reward(uuid, uuid)', 'EXECUTE')
    and not has_function_privilege('anon', 'public.redeem_reward(uuid, uuid)', 'EXECUTE')
    and not has_function_privilege('authenticated', 'public.redeem_reward(uuid, uuid)', 'EXECUTE')
);

select verify_tmp.assert_true(
    'All reward_transactions FKs use ON DELETE RESTRICT (confdeltype = r)',
    not exists (
        select 1
        from pg_constraint c
        where c.conrelid = 'public.reward_transactions'::regclass
          and c.contype = 'f'
          and c.confdeltype <> 'r'
    )
);

-- 2. End-to-end SQL behavior, RLS, GUC spoof resistance, transitions, earn/redeem/reversal & immutability
do $$
declare
    v_host uuid := '11111111-1111-1111-1111-111111111101';
    v_member uuid := '11111111-1111-1111-1111-111111111102';
    v_staff uuid := '11111111-1111-1111-1111-111111111103';
    v_admin uuid := '11111111-1111-1111-1111-111111111104';
    v_menu_id uuid;
    v_room_id uuid;
    v_empty_room_id uuid;
    v_grp_order_id uuid;
    v_solo_order_id uuid;
    v_solo_order2_id uuid;
    v_reward_id uuid;
    v_unused_reward_id uuid;
    v_earn_tx_id uuid;
    v_cnt bigint;
    v_err text;
begin
    insert into auth.users (id, email)
    values
        (v_host, 'verify-host@test.local'),
        (v_member, 'verify-member@test.local'),
        (v_staff, 'verify-staff@test.local'),
        (v_admin, 'verify-admin@test.local')
    on conflict (id) do nothing;

    insert into public.profiles (id, display_name, email, role)
    values
        (v_host, 'Verify Host', 'verify-host@test.local', 'customer'),
        (v_member, 'Verify Member', 'verify-member@test.local', 'customer'),
        (v_staff, 'Verify Staff', 'verify-staff@test.local', 'staff'),
        (v_admin, 'Verify Admin', 'verify-admin@test.local', 'admin')
    on conflict (id) do update set role = excluded.role;

    select id into v_menu_id from public.menu_items where is_available = true limit 1;
    if v_menu_id is null then
        insert into public.menu_items (name, category, base_price, is_available, supports_customization)
        values ('Verify Latte', 'Coffee', 25000, true, false)
        returning id into v_menu_id;
    end if;

    insert into public.reward_catalog (title, description, points_cost, is_available, stock_qty)
    values ('Verify Reward', 'Ephemeral rollback test reward', 4, true, 2)
    returning id into v_reward_id;

    insert into public.reward_catalog (title, description, points_cost, is_available, stock_qty)
    values ('Unused Verify Reward', 'Deletable unreferenced catalog item', 10, true, 5)
    returning id into v_unused_reward_id;

    -- Empty room cannot be locked directly
    perform verify_tmp.act_as(v_host, 'authenticated');
    insert into public.order_rooms (room_code, title, host_user_id)
    values ('EMPT8888', 'Empty Room', v_host)
    returning id into v_empty_room_id;

    v_err := verify_tmp.try_sql(format('update public.order_rooms set status = ''locked'' where id = %L::uuid', v_empty_room_id));
    perform verify_tmp.assert_true('Empty room cannot be locked directly', position('empty_room_order' in v_err) > 0);

    -- Create populated room + join member + add item
    insert into public.order_rooms (room_code, title, host_user_id)
    values ('VRFY9999', 'Verify Rollback Room', v_host)
    returning id into v_room_id;

    perform verify_tmp.act_as(v_member, 'authenticated');
    perform public.join_room_by_code('VRFY9999');

    -- Spoofing old GUC cannot allow direct UPDATE to submitted while open (blocked by trigger/RLS)
    perform verify_tmp.act_as(v_host, 'authenticated');
    perform set_config('cuppaclub.allow_room_submit', 'on', true);
    v_err := verify_tmp.try_sql(format('update public.order_rooms set status = ''submitted'' where id = %L::uuid', v_room_id));
    perform verify_tmp.assert_true(
        'Direct UPDATE open->submitted blocked even with GUC spoofed: ' || v_err,
        position('invalid_room_status_transition' in lower(v_err)) > 0
        or position('row-level security' in lower(v_err)) > 0
    );

    -- Forging order status / payment_status / totals blocked on INSERT
    v_err := verify_tmp.try_sql(format('insert into public.orders (order_number, customer_id, status) values (''FORGE-1'', %L::uuid, ''Completed'')', v_host));
    perform verify_tmp.assert_true('Order INSERT status forging blocked', position('order_must_start_waiting' in v_err) > 0);
    v_err := verify_tmp.try_sql(format('insert into public.orders (order_number, customer_id, payment_status) values (''FORGE-2'', %L::uuid, ''paid_sim'')', v_host));
    perform verify_tmp.assert_true('Order INSERT payment_status forging blocked', position('order_must_start_pending' in v_err) > 0);

    -- Create legitimate group parent order & item
    insert into public.orders (order_number, customer_id, room_id)
    values ('GRP-VRFY-001', v_host, v_room_id)
    returning id into v_grp_order_id;

    insert into public.order_items (order_id, menu_item_id, member_user_id, item_name_snapshot, unit_base_price, options_extra_price, quantity, line_total)
    values (v_grp_order_id, v_menu_id, v_host, 'Verify Latte', 25000, 0, 1, 25000);

    -- Member creates two solo orders (to verify both earn update orders!)
    perform verify_tmp.act_as(v_member, 'authenticated');
    insert into public.orders (order_number, customer_id, room_id)
    values ('SOLO-VRFY-001', v_member, null)
    returning id into v_solo_order_id;
    insert into public.order_items (order_id, menu_item_id, member_user_id, item_name_snapshot, unit_base_price, options_extra_price, quantity, line_total)
    values (v_solo_order_id, v_menu_id, v_member, 'Verify Latte', 25000, 0, 1, 25000);

    insert into public.orders (order_number, customer_id, room_id)
    values ('SOLO-VRFY-002', v_member, null)
    returning id into v_solo_order2_id;
    insert into public.order_items (order_id, menu_item_id, member_user_id, item_name_snapshot, unit_base_price, options_extra_price, quantity, line_total)
    values (v_solo_order2_id, v_menu_id, v_member, 'Verify Latte', 25000, 0, 1, 25000);

    -- Customer isolation: host cannot see member solo order
    perform verify_tmp.act_as(v_host, 'authenticated');
    select count(*) into v_cnt from public.orders where id = v_solo_order_id;
    perform verify_tmp.assert_true('Host cannot read foreign customer solo order', v_cnt = 0);

    -- Staff view while room is open: group order hidden, solo orders visible
    perform verify_tmp.act_as(v_staff, 'authenticated');
    select count(*) into v_cnt from public.orders where id = v_grp_order_id;
    perform verify_tmp.assert_true('Staff cannot see open room order', v_cnt = 0);
    select count(*) into v_cnt from public.orders where id = v_solo_order_id;
    perform verify_tmp.assert_true('Staff can see solo order', v_cnt = 1);

    -- Host locks room; direct UPDATE after lock fails even as Host with GUC spoofed
    perform verify_tmp.act_as(v_host, 'authenticated');
    update public.order_rooms set status = 'locked' where id = v_room_id;

    perform set_config('cuppaclub.allow_room_submit', 'on', true);
    select verify_tmp.affected_rows(format('update public.order_rooms set status = ''submitted'' where id = %L::uuid', v_room_id)) into v_cnt;
    perform verify_tmp.assert_true('Direct UPDATE locked->submitted affects 0 rows under RLS even with GUC spoofed', v_cnt = 0);

    -- Member joining locked room blocked
    perform verify_tmp.act_as(v_staff, 'authenticated');
    select count(*) into v_cnt from public.orders where id = v_grp_order_id;
    perform verify_tmp.assert_true('Staff cannot see locked room order', v_cnt = 0);

    v_err := verify_tmp.try_sql(format('select * from public.confirm_order_payment_sim(%L::uuid, ''cashier_sim'')', v_grp_order_id));
    perform verify_tmp.assert_true('Staff blocked from confirm_order_payment_sim on locked unsubmitted room', position('room_not_submitted' in v_err) > 0);

    -- Non-host member cannot submit room
    perform verify_tmp.act_as(v_member, 'authenticated');
    v_err := verify_tmp.try_sql(format('select * from public.submit_room_order(%L::uuid)', v_room_id));
    perform verify_tmp.assert_true('Non-host member blocked from submit_room_order', position('forbidden_host_or_staff_only' in v_err) > 0);

    -- Host submits via RPC -> now visible to Staff; repeat call idempotent
    perform verify_tmp.act_as(v_host, 'authenticated');
    perform verify_tmp.assert_true(
        'submit_room_order submits locked room',
        (select count(*) from public.submit_room_order(v_room_id) where room_status = 'submitted' and not already_submitted) = 1
    );
    perform verify_tmp.assert_true(
        'submit_room_order repeat is idempotent',
        (select count(*) from public.submit_room_order(v_room_id) where room_status = 'submitted' and already_submitted) = 1
    );

    perform verify_tmp.act_as(v_staff, 'authenticated');
    select count(*) into v_cnt from public.orders where id = v_grp_order_id;
    perform verify_tmp.assert_true('Staff sees submitted room order', v_cnt = 1);

    -- Customer cannot confirm payment or update payment_status directly
    perform verify_tmp.act_as(v_host, 'authenticated');
    v_err := verify_tmp.try_sql(format('select * from public.confirm_order_payment_sim(%L::uuid, ''cashier_sim'')', v_grp_order_id));
    perform verify_tmp.assert_true('Customer blocked from confirm_order_payment_sim', position('forbidden_staff_only' in v_err) > 0);

    v_err := verify_tmp.try_sql(format('update public.orders set payment_status = ''paid_sim'' where id = %L::uuid', v_grp_order_id));
    perform verify_tmp.assert_true('Customer blocked from direct UPDATE(payment_status)', position('permission denied' in lower(v_err)) > 0);

    -- Sequence 1: Staff confirms payment first -> idempotent repeat -> Waiting -> Preparing -> Ready -> Completed -> Earn fires
    perform verify_tmp.act_as(v_staff, 'authenticated');
    perform verify_tmp.assert_true(
        'confirm_order_payment_sim marks paid_sim',
        (select count(*) from public.confirm_order_payment_sim(v_grp_order_id, 'cashier_sim') where payment_status = 'paid_sim' and not already_paid) = 1
    );
    perform verify_tmp.assert_true(
        'confirm_order_payment_sim repeat is idempotent',
        (select count(*) from public.confirm_order_payment_sim(v_grp_order_id, 'cashier_sim') where already_paid) = 1
    );

    update public.orders set status = 'Preparing' where id = v_grp_order_id;
    update public.orders set status = 'Ready' where id = v_grp_order_id;

    -- Before Completed: no earn yet
    reset role;
    select count(*) into v_cnt from public.reward_transactions where order_id = v_grp_order_id and tx_type = 'earn';
    perform verify_tmp.assert_true('No earn before order is Completed', v_cnt = 0);

    perform verify_tmp.act_as(v_staff, 'authenticated');
    update public.orders set status = 'Completed' where id = v_grp_order_id;

    reset role;
    select id into v_earn_tx_id from public.reward_transactions where order_id = v_grp_order_id and tx_type = 'earn';
    perform verify_tmp.assert_true('Earn trigger awarded 5 pts after paid_sim + Completed', v_earn_tx_id is not null and (select points_delta from public.reward_transactions where id = v_earn_tx_id) = 5);

    -- Sequence 2: Completed BEFORE paid_sim -> earn must STILL fire only when paid_sim is confirmed
    perform verify_tmp.act_as(v_staff, 'authenticated');
    update public.orders set status = 'Preparing' where id = v_solo_order2_id;
    update public.orders set status = 'Ready' where id = v_solo_order2_id;
    update public.orders set status = 'Completed' where id = v_solo_order2_id;

    reset role;
    select count(*) into v_cnt from public.reward_transactions where order_id = v_solo_order2_id and tx_type = 'earn';
    perform verify_tmp.assert_true('Completed without payment_status=paid_sim awards 0 pts', v_cnt = 0);

    perform verify_tmp.act_as(v_staff, 'authenticated');
    perform public.confirm_order_payment_sim(v_solo_order2_id, 'qris_sim');

    reset role;
    select count(*) into v_cnt from public.reward_transactions where order_id = v_solo_order2_id and tx_type = 'earn' and points_delta = 5;
    perform verify_tmp.assert_true('Earn trigger awarded 5 pts when paid_sim occurs after Completed', v_cnt = 1);

    -- Immutability check on reward_transactions
    v_err := verify_tmp.try_sql(format('delete from public.reward_transactions where id = %L::uuid', v_earn_tx_id));
    perform verify_tmp.assert_true('Immutability trigger blocks DELETE on reward_transactions', position('append-only' in v_err) > 0);
    v_err := verify_tmp.try_sql(format('update public.reward_transactions set points_delta = 999 where id = %L::uuid', v_earn_tx_id));
    perform verify_tmp.assert_true('Immutability trigger blocks UPDATE on reward_transactions', position('append-only' in v_err) > 0);

    -- Verify runtime EXECUTE denial for anon and authenticated BEFORE any temporary grant
    reset role;
    perform verify_tmp.act_as(null, 'anon');
    v_err := verify_tmp.try_sql(format('select * from public.redeem_reward(%L::uuid, %L::uuid)', v_reward_id, gen_random_uuid()));
    perform verify_tmp.assert_true(
        'anon blocked from executing redeem_reward: ' || v_err,
        position('permission denied' in lower(v_err)) > 0
    );

    reset role;
    perform verify_tmp.act_as(v_host, 'authenticated');
    v_err := verify_tmp.try_sql(format('select * from public.redeem_reward(%L::uuid, %L::uuid)', v_reward_id, gen_random_uuid()));
    perform verify_tmp.assert_true(
        'authenticated blocked from executing redeem_reward: ' || v_err,
        position('permission denied' in lower(v_err)) > 0
    );

    -- Temporarily grant EXECUTE inside this ROLLBACK transaction ONLY to exercise redeem_reward business logic
    reset role;
    grant execute on function public.redeem_reward(uuid, uuid) to authenticated;

    -- Redeem 4 pts -> 1 pt left; verify FK RESTRICT blocks deleting used reward but unused reward deletes cleanly
    perform verify_tmp.act_as(v_host, 'authenticated');
    perform public.redeem_reward(v_reward_id, gen_random_uuid());

    reset role;
    v_err := verify_tmp.try_sql(format('delete from public.reward_catalog where id = %L::uuid', v_reward_id));
    perform verify_tmp.assert_true(
        'ON DELETE RESTRICT blocks deleting reward referenced by ledger: ' || v_err,
        position('foreign key' in lower(v_err)) > 0 or position('restrict' in lower(v_err)) > 0 or position('violates' in lower(v_err)) > 0
    );
    delete from public.reward_catalog where id = v_unused_reward_id;

    -- Staff blocked from reverse_reward_earn; Admin succeeds and duplicate reversal is idempotent
    perform verify_tmp.act_as(v_staff, 'authenticated');
    v_err := verify_tmp.try_sql(format('select * from public.reverse_reward_earn(%L::uuid, ''Staff cannot reverse'', ''cashier_refund'')', v_earn_tx_id));
    perform verify_tmp.assert_true('Staff blocked from reverse_reward_earn', position('forbidden_admin_only' in v_err) > 0);

    perform verify_tmp.act_as(v_admin, 'authenticated');
    perform verify_tmp.assert_true(
        'Admin reverse_reward_earn succeeds once',
        (select count(*) from public.reverse_reward_earn(v_earn_tx_id, 'Rollback test refund', 'cashier_refund') where not already_reversed and balance_after = -4) = 1
    );
    perform verify_tmp.assert_true(
        'Admin reverse_reward_earn repeat is idempotent',
        (select count(*) from public.reverse_reward_earn(v_earn_tx_id, 'Duplicate attempt', 'cashier_refund') where already_reversed and balance_after = -4) = 1
    );

    -- Subsequent redeem blocked due to negative_balance (reward still has stock_qty = 1)
    perform verify_tmp.act_as(v_host, 'authenticated');
    v_err := verify_tmp.try_sql(format('select * from public.redeem_reward(%L::uuid, %L::uuid)', v_reward_id, gen_random_uuid()));
    perform verify_tmp.assert_true('Redeem blocked on negative balance: ' || v_err, position('negative_balance' in v_err) > 0);

    -- Member with positive balance still blocked on out_of_stock when stock reaches 0
    reset role;
    update public.reward_catalog set stock_qty = 0 where id = v_reward_id;
    perform verify_tmp.act_as(v_member, 'authenticated');
    v_err := verify_tmp.try_sql(format('select * from public.redeem_reward(%L::uuid, %L::uuid)', v_reward_id, gen_random_uuid()));
    perform verify_tmp.assert_true('Redeem blocked on out_of_stock: ' || v_err, position('out_of_stock' in v_err) > 0);

    -- Immediately revoke temporary EXECUTE grant and re-verify denial even before ROLLBACK
    reset role;
    revoke execute on function public.redeem_reward(uuid, uuid) from authenticated;
    perform verify_tmp.assert_true(
        'redeem_reward EXECUTE revoked from authenticated before rollback',
        not has_function_privilege('authenticated', 'public.redeem_reward(uuid, uuid)', 'EXECUTE')
    );
    perform verify_tmp.act_as(v_host, 'authenticated');
    v_err := verify_tmp.try_sql(format('select * from public.redeem_reward(%L::uuid, %L::uuid)', v_reward_id, gen_random_uuid()));
    perform verify_tmp.assert_true(
        'authenticated blocked from executing redeem_reward after revoke: ' || v_err,
        position('permission denied' in lower(v_err)) > 0
    );
    reset role;
end $$;

rollback;
