-- Integration test & verification script for migration 20261130010000_private_checkout_item_delete_and_room_management.sql
-- Executes inside a single BEGIN ... ROLLBACK transaction with lock_timeout and leaves ZERO persistent changes.
\set ON_ERROR_STOP on
\set QUIET on

begin;
set local lock_timeout = '3s';
set local statement_timeout = '15s';

create schema if not exists verify_pc_tmp;

create function verify_pc_tmp.act_as(p_user uuid, p_role text default 'authenticated') returns void language plpgsql as $$
begin
    perform set_config('request.jwt.claim.sub', coalesce(p_user::text, ''), true);
    perform set_config('request.jwt.claims', json_build_object('sub', coalesce(p_user::text, ''), 'role', p_role)::text, true);
    execute format('set local role %I', p_role);
end $$;

create function verify_pc_tmp.assert_true(p_name text, p_ok boolean) returns void language plpgsql as $$
begin
    if p_ok then
        raise notice 'PASS  %', p_name;
    else
        raise exception 'FAIL  %', p_name;
    end if;
end $$;

create function verify_pc_tmp.try_sql(p_sql text) returns text language plpgsql as $$
begin
    execute p_sql;
    return 'OK';
exception when others then
    return sqlerrm;
end $$;

grant usage on schema verify_pc_tmp to anon, authenticated;
grant execute on all functions in schema verify_pc_tmp to anon, authenticated;

-- 1. Privilege checks
select verify_pc_tmp.assert_true(
    'Direct DELETE revoked from anon and authenticated on order_items and order_rooms',
    not has_table_privilege('anon', 'public.order_items', 'DELETE')
    and not has_table_privilege('authenticated', 'public.order_items', 'DELETE')
    and not has_table_privilege('anon', 'public.order_rooms', 'DELETE')
    and not has_table_privilege('authenticated', 'public.order_rooms', 'DELETE')
);

select verify_pc_tmp.assert_true(
    'All 5 new RPCs granted to authenticated and denied to anon',
    has_function_privilege('authenticated', 'public.create_private_order(jsonb,text)', 'EXECUTE')
    and not has_function_privilege('anon', 'public.create_private_order(jsonb,text)', 'EXECUTE')
    and has_function_privilege('authenticated', 'public.delete_own_room_order_item(uuid)', 'EXECUTE')
    and not has_function_privilege('anon', 'public.delete_own_room_order_item(uuid)', 'EXECUTE')
    and has_function_privilege('authenticated', 'public.cancel_order_room(uuid)', 'EXECUTE')
    and not has_function_privilege('anon', 'public.cancel_order_room(uuid)', 'EXECUTE')
    and has_function_privilege('authenticated', 'public.archive_order_room(uuid)', 'EXECUTE')
    and not has_function_privilege('anon', 'public.archive_order_room(uuid)', 'EXECUTE')
    and has_function_privilege('authenticated', 'public.delete_empty_order_room(uuid)', 'EXECUTE')
    and not has_function_privilege('anon', 'public.delete_empty_order_room(uuid)', 'EXECUTE')
);

-- 2. End-to-end checks for Private Checkout, Delete Own Room Item, and Room Management
do $$
declare
    v_host uuid := '22222222-2222-2222-2222-222222222201';
    v_member uuid := '22222222-2222-2222-2222-222222222202';
    v_staff uuid := '22222222-2222-2222-2222-222222222203';
    v_menu_id uuid;
    v_unavail_menu_id uuid;
    v_option_id uuid;
    v_option_extra numeric(12,2) := 0;
    v_base_price numeric(12,2);
    v_solo_res record;
    v_solo_item_id uuid;
    v_room_open_id uuid;
    v_room_delall_id uuid;
    v_room_empty_id uuid;
    v_room_cancel_id uuid;
    v_grp_order_id uuid;
    v_delall_order_id uuid;
    v_host_item_id uuid;
    v_member_item_id uuid;
    v_delall_item_id uuid;
    v_del_res record;
    v_cancel_res record;
    v_arch_res record;
    v_empty_res record;
    v_err text;
    v_cnt bigint;
    v_orders_before bigint;
    v_orders_after bigint;
    v_items_before bigint;
    v_items_after bigint;
begin
    insert into auth.users (id, email)
    values
        (v_host, 'pc-host@test.local'),
        (v_member, 'pc-member@test.local'),
        (v_staff, 'pc-staff@test.local')
    on conflict (id) do nothing;

    insert into public.profiles (id, display_name, email, role)
    values
        (v_host, 'PC Host', 'pc-host@test.local', 'customer'),
        (v_member, 'PC Member', 'pc-member@test.local', 'customer'),
        (v_staff, 'PC Staff', 'pc-staff@test.local', 'staff')
    on conflict (id) do update set role = excluded.role;

    insert into public.menu_items (name, category, base_price, is_available, supports_customization)
    values ('Verify Solo Espresso', 'Coffee', 25000, true, true)
    returning id, base_price into v_menu_id, v_base_price;

    insert into public.menu_items (name, category, base_price, is_available, supports_customization)
    values ('Verify Unavailable Espresso', 'Coffee', 25000, false, false)
    returning id into v_unavail_menu_id;

    insert into public.menu_options (menu_item_id, option_group, option_name, extra_price, is_available)
    values (v_menu_id, 'milk', 'Oat Milk', 5000, true)
    returning id, extra_price into v_option_id, v_option_extra;

    -- A. Private Checkout
    perform verify_pc_tmp.act_as(v_host, 'authenticated');

    v_err := verify_pc_tmp.try_sql('select * from public.create_private_order(''[]''::jsonb, ''cashier_sim'')');
    perform verify_pc_tmp.assert_true('Empty private checkout rejected', v_err like '%empty_private_order%');

    v_err := verify_pc_tmp.try_sql(format(
        'select * from public.create_private_order(jsonb_build_array(jsonb_build_object(''menu_item_id'', %L, ''quantity'', 1)), ''crypto_fake'')',
        v_menu_id));
    perform verify_pc_tmp.assert_true('Invalid payment method rejected', v_err like '%invalid_payment_method%');

    v_err := verify_pc_tmp.try_sql(format(
        'select * from public.create_private_order(jsonb_build_array(jsonb_build_object(''menu_item_id'', %L, ''quantity'', ''999999999999'')), ''cashier_sim'')',
        v_menu_id));
    perform verify_pc_tmp.assert_true('Oversized quantity string raises Invalid item quantity instead of numeric overflow', v_err like '%Invalid item quantity%');

    select count(*) into v_orders_before from public.orders where customer_id = v_host and room_id is null;
    select count(*) into v_items_before from public.order_items i join public.orders o on o.id = i.order_id where o.customer_id = v_host and o.room_id is null;

    v_err := verify_pc_tmp.try_sql(format(
        'select * from public.create_private_order(jsonb_build_array(jsonb_build_object(''menu_item_id'', %L, ''quantity'', 1), jsonb_build_object(''menu_item_id'', %L, ''quantity'', 1)), ''cashier_sim'')',
        v_menu_id, v_unavail_menu_id));

    select count(*) into v_orders_after from public.orders where customer_id = v_host and room_id is null;
    select count(*) into v_items_after from public.order_items i join public.orders o on o.id = i.order_id where o.customer_id = v_host and o.room_id is null;
    perform verify_pc_tmp.assert_true(
        'Multi-item private checkout rolls back atomically on unavailable item with zero orphan rows',
        v_err like '%currently unavailable%' and v_orders_after = v_orders_before and v_items_after = v_items_before
    );

    select * into v_solo_res
    from public.create_private_order(
        jsonb_build_array(
            jsonb_build_object(
                'menu_item_id', v_menu_id,
                'quantity', 2,
                'options_snapshot', jsonb_build_array(jsonb_build_object('option_id', v_option_id)),
                'notes', 'Less ice'
            )
        ),
        'qris_sim'
    );

    perform verify_pc_tmp.assert_true(
        'Private checkout creates Waiting solo order with authoritative server total (2 * 30000 = 60000)',
        v_solo_res.order_id is not null
        and v_solo_res.order_number like 'SOLO-%'
        and v_solo_res.status = 'Waiting'
        and v_solo_res.payment_status = 'pending'
        and v_solo_res.payment_method = 'qris_sim'
        and v_solo_res.item_count = 2
        and v_solo_res.total_amount = (v_base_price + v_option_extra) * 2
    );

    select i.id into v_solo_item_id
    from public.order_items i
    where i.order_id = v_solo_res.order_id
    limit 1;

    v_err := verify_pc_tmp.try_sql(format('select * from public.delete_own_room_order_item(%L)', v_solo_item_id));
    perform verify_pc_tmp.assert_true('Solo order item cannot be deleted via delete_own_room_order_item', v_err like '%not_room_order_item%');

    -- Verify Staff can immediately see and confirm payment for solo order
    perform verify_pc_tmp.act_as(v_staff, 'authenticated');
    select count(*) into v_cnt from public.orders where id = v_solo_res.order_id;
    perform verify_pc_tmp.assert_true('Staff immediately sees private solo order', v_cnt = 1);

    perform public.confirm_order_payment_sim(v_solo_res.order_id, 'qris_sim');
    update public.orders set status = 'Preparing' where id = v_solo_res.order_id;
    update public.orders set status = 'Ready' where id = v_solo_res.order_id;
    update public.orders set status = 'Completed' where id = v_solo_res.order_id;

    select count(*) into v_cnt from public.order_status_history where order_id = v_solo_res.order_id;
    perform verify_pc_tmp.assert_true('Private order logs full 4-step order_status_history', v_cnt = 4);

    -- B. Delete Own Room Order Item + totals recalculation
    perform verify_pc_tmp.act_as(v_host, 'authenticated');
    insert into public.order_rooms (room_code, title, host_user_id, status)
    values ('DELOWN01', 'Delete Own Item Room', v_host, 'open')
    returning id into v_room_open_id;

    perform verify_pc_tmp.act_as(v_member, 'authenticated');
    perform public.join_room_by_code('DELOWN01');

    perform verify_pc_tmp.act_as(v_host, 'authenticated');
    insert into public.orders (order_number, customer_id, room_id, status, payment_method, payment_status, subtotal, discount_amount, total_amount)
    values ('GRP-DELOWN-01', v_host, v_room_open_id, 'Waiting', 'cashier_sim', 'pending', 0, 0, 0)
    returning id into v_grp_order_id;

    insert into public.order_items (order_id, menu_item_id, member_user_id, item_name_snapshot, unit_base_price, options_snapshot, options_extra_price, quantity, line_total, notes)
    values (v_grp_order_id, v_menu_id, v_host, '', 0, '[]'::jsonb, 0, 1, 0, 'Host drink')
    returning id into v_host_item_id;

    perform verify_pc_tmp.act_as(v_member, 'authenticated');
    insert into public.order_items (order_id, menu_item_id, member_user_id, item_name_snapshot, unit_base_price, options_snapshot, options_extra_price, quantity, line_total, notes)
    values (v_grp_order_id, v_menu_id, v_member, '', 0, '[]'::jsonb, 0, 2, 0, 'Member drink')
    returning id into v_member_item_id;

    -- Member cannot delete Host's item
    v_err := verify_pc_tmp.try_sql(format('select * from public.delete_own_room_order_item(%L)', v_host_item_id));
    perform verify_pc_tmp.assert_true('Member forbidden from deleting host item', v_err like '%forbidden_not_item_owner%');

    -- Host cannot delete Member's item either
    perform verify_pc_tmp.act_as(v_host, 'authenticated');
    v_err := verify_pc_tmp.try_sql(format('select * from public.delete_own_room_order_item(%L)', v_member_item_id));
    perform verify_pc_tmp.assert_true('Host forbidden from deleting member item', v_err like '%forbidden_not_item_owner%');

    -- Member can delete their own item while room is open, recalculating totals (75000 -> 25000)
    perform verify_pc_tmp.act_as(v_member, 'authenticated');
    select * into v_del_res from public.delete_own_room_order_item(v_member_item_id);
    perform verify_pc_tmp.assert_true(
        'Member deletes own open room item and recalculates order totals',
        v_del_res.deleted_item_id = v_member_item_id
        and v_del_res.remaining_item_count = 1
        and v_del_res.order_subtotal = 25000
        and v_del_res.order_total_amount = 25000
    );

    -- Direct DELETE via table privilege fails
    v_err := verify_pc_tmp.try_sql(format('delete from public.order_items where id = %L', v_host_item_id));
    perform verify_pc_tmp.assert_true('Direct DELETE on order_items denied by privilege', v_err like '%permission denied%');

    -- Lock room -> host CANNOT delete item after lock
    perform verify_pc_tmp.act_as(v_host, 'authenticated');
    update public.order_rooms set status = 'locked' where id = v_room_open_id;

    v_err := verify_pc_tmp.try_sql(format('select * from public.delete_own_room_order_item(%L)', v_host_item_id));
    perform verify_pc_tmp.assert_true('Cannot delete own item after room is locked', v_err like '%room_not_open%');

    -- Host CANNOT cancel locked room or delete non-empty room or archive before Completed
    v_err := verify_pc_tmp.try_sql(format('select * from public.cancel_order_room(%L)', v_room_open_id));
    perform verify_pc_tmp.assert_true('Cannot cancel locked room', v_err like '%room_not_open%');

    v_err := verify_pc_tmp.try_sql(format('select * from public.delete_empty_order_room(%L)', v_room_open_id));
    perform verify_pc_tmp.assert_true('Cannot delete locked room with order', v_err like '%room_cannot_be_deleted_status%');

    v_err := verify_pc_tmp.try_sql(format('select * from public.archive_order_room(%L)', v_room_open_id));
    perform verify_pc_tmp.assert_true('Cannot archive unsubmitted room', v_err like '%room_not_submitted%');

    -- Submit room -> still Waiting, archive must reject until order is Completed
    perform public.submit_room_order(v_room_open_id);

    v_err := verify_pc_tmp.try_sql(format('select * from public.delete_own_room_order_item(%L)', v_host_item_id));
    perform verify_pc_tmp.assert_true('Cannot delete item after room is submitted', v_err like '%room_not_open%');

    v_err := verify_pc_tmp.try_sql(format('select * from public.archive_order_room(%L)', v_room_open_id));
    perform verify_pc_tmp.assert_true('Cannot archive room while order is not Completed', v_err like '%room_order_not_completed%');

    -- Member cannot archive even after Completed; host CAN archive cleanly & idempotently
    perform verify_pc_tmp.act_as(v_staff, 'authenticated');
    perform public.confirm_order_payment_sim(v_grp_order_id, 'cashier_sim');
    update public.orders set status = 'Preparing' where id = v_grp_order_id;
    update public.orders set status = 'Ready' where id = v_grp_order_id;
    update public.orders set status = 'Completed' where id = v_grp_order_id;

    perform verify_pc_tmp.act_as(v_member, 'authenticated');
    v_err := verify_pc_tmp.try_sql(format('select * from public.archive_order_room(%L)', v_room_open_id));
    perform verify_pc_tmp.assert_true('Non-host cannot archive room', v_err like '%forbidden_host_only%');

    perform verify_pc_tmp.act_as(v_host, 'authenticated');
    select * into v_arch_res from public.archive_order_room(v_room_open_id);
    perform verify_pc_tmp.assert_true(
        'Host archives completed submitted room without removing order',
        v_arch_res.room_id = v_room_open_id and v_arch_res.archived_at is not null and not v_arch_res.already_archived
    );

    select * into v_arch_res from public.archive_order_room(v_room_open_id);
    perform verify_pc_tmp.assert_true('Archive RPC is idempotent on repeat calls', v_arch_res.already_archived);

    -- Direct client attempt to clear archived_at is rejected (both RLS + trigger)
    perform verify_pc_tmp.act_as(v_host, 'authenticated');
    update public.order_rooms set archived_at = null where id = v_room_open_id;
    get diagnostics v_cnt = row_count;
    perform verify_pc_tmp.assert_true('RLS blocks direct client mutation of submitted/archived room', v_cnt = 0);

    -- Preserves order & Staff visibility
    perform verify_pc_tmp.act_as(v_staff, 'authenticated');
    select count(*) into v_cnt from public.orders where id = v_grp_order_id and status = 'Completed';
    perform verify_pc_tmp.assert_true('Archived room preserves Completed parent order & history', v_cnt = 1);

    -- C. Cancel Open Room (with pending order preserved) + block delete when order exists
    perform verify_pc_tmp.act_as(v_host, 'authenticated');
    insert into public.order_rooms (room_code, title, host_user_id, status)
    values ('CANC0001', 'Cancel Room With Order', v_host, 'open')
    returning id into v_room_cancel_id;

    insert into public.orders (order_number, customer_id, room_id, status, payment_method, payment_status, subtotal, discount_amount, total_amount)
    values ('GRP-CANC-01', v_host, v_room_cancel_id, 'Waiting', 'cashier_sim', 'pending', 0, 0, 0);

    perform verify_pc_tmp.act_as(v_member, 'authenticated');
    v_err := verify_pc_tmp.try_sql(format('select * from public.cancel_order_room(%L)', v_room_cancel_id));
    perform verify_pc_tmp.assert_true('Non-host cannot cancel open room', v_err like '%forbidden_host_only%');

    perform verify_pc_tmp.act_as(v_host, 'authenticated');
    select * into v_cancel_res from public.cancel_order_room(v_room_cancel_id);
    perform verify_pc_tmp.assert_true(
        'Host cancels open room and cancels pending draft order without deleting it',
        v_cancel_res.status = 'cancelled' and v_cancel_res.cancelled_order_id is not null
    );

    v_err := verify_pc_tmp.try_sql(format('select * from public.delete_empty_order_room(%L)', v_room_cancel_id));
    perform verify_pc_tmp.assert_true('Cannot delete cancelled room that has a recorded order row', v_err like '%room_has_related_orders%');

    -- D. Delete Empty Room (zero orders, zero items, host only)
    insert into public.order_rooms (room_code, title, host_user_id, status)
    values ('EMPTY001', 'Empty Room', v_host, 'open')
    returning id into v_room_empty_id;

    -- Joining another member blocks empty deletion
    perform verify_pc_tmp.act_as(v_member, 'authenticated');
    perform public.join_room_by_code('EMPTY001');

    perform verify_pc_tmp.act_as(v_host, 'authenticated');
    v_err := verify_pc_tmp.try_sql(format('select * from public.delete_empty_order_room(%L)', v_room_empty_id));
    perform verify_pc_tmp.assert_true('Cannot delete room after another member joined', v_err like '%room_has_other_members%');

    -- Truly empty host-only room CAN be deleted permanently
    insert into public.order_rooms (room_code, title, host_user_id, status)
    values ('EMPTY002', 'Host Only Empty Room', v_host, 'open')
    returning id into v_room_empty_id;

    select * into v_empty_res from public.delete_empty_order_room(v_room_empty_id);
    perform verify_pc_tmp.assert_true(
        'Host deletes truly empty room permanently',
        v_empty_res.deleted_room_id = v_room_empty_id and v_empty_res.room_code = 'EMPTY002'
    );

    select count(*) into v_cnt from public.order_rooms where id = v_room_empty_id;
    perform verify_pc_tmp.assert_true('Deleted empty room no longer exists', v_cnt = 0);

    -- E. Deleting last item in an open room resets totals to 0 and prevents locking
    insert into public.order_rooms (room_code, title, host_user_id, status)
    values ('DELALL01', 'Delete Last Item Room', v_host, 'open')
    returning id into v_room_delall_id;

    insert into public.orders (order_number, customer_id, room_id, status, payment_method, payment_status, subtotal, discount_amount, total_amount)
    values ('GRP-DELALL-01', v_host, v_room_delall_id, 'Waiting', 'cashier_sim', 'pending', 0, 0, 0)
    returning id into v_delall_order_id;

    insert into public.order_items (order_id, menu_item_id, member_user_id, item_name_snapshot, unit_base_price, options_snapshot, options_extra_price, quantity, line_total, notes)
    values (v_delall_order_id, v_menu_id, v_host, '', 0, '[]'::jsonb, 0, 1, 0, 'Only host drink')
    returning id into v_delall_item_id;

    select * into v_del_res from public.delete_own_room_order_item(v_delall_item_id);
    v_err := verify_pc_tmp.try_sql(format('update public.order_rooms set status = ''locked'' where id = %L', v_room_delall_id));
    perform verify_pc_tmp.assert_true(
        'Deleting last open room item returns 0 totals and subsequent lock fails with empty_room_order',
        v_del_res.deleted_item_id = v_delall_item_id
        and v_del_res.remaining_item_count = 0
        and v_del_res.order_subtotal = 0
        and v_del_res.order_total_amount = 0
        and v_err like '%empty_room_order%'
    );
end $$;

rollback;
