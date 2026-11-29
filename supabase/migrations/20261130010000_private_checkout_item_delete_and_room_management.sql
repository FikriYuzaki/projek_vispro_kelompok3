-- Migration: Private Checkout (Pesan Sendiri), Delete Own Room Order Item, and Room Management (Cancel, Archive, Delete Empty)
-- STATUS: LOCAL DRAFT / PENDING APPROVAL. Do not apply to Production without project owner sign-off.
-- Non-destructive and idempotent. Safe to run after 20261129181000_sweet_rewards_earn_redeem_reversal.sql.

-- ============================================================================
-- 1. Add archived_at column and supporting index on public.order_rooms
-- ============================================================================
alter table public.order_rooms
    add column if not exists archived_at timestamptz;

create index if not exists idx_order_rooms_host_archived
    on public.order_rooms (host_user_id, archived_at, created_at desc);

-- ============================================================================
-- 2. Extend enforce_order_room_integrity() to guard archived_at transitions
--    Preserves existing state machine: open -> locked -> submitted, open -> cancelled.
--    archived_at may ONLY be set when status stays 'submitted', and cannot be cleared.
-- ============================================================================
create or replace function public.enforce_order_room_integrity()
returns trigger
language plpgsql
security definer
set search_path = public, pg_temp
as $$
declare
    v_has_items boolean;
begin
    if tg_op = 'INSERT' then
        new.room_code := upper(trim(coalesce(new.room_code, '')));
        if char_length(new.room_code) < 4 or char_length(new.room_code) > 16 then
            raise exception 'invalid_room_code' using errcode = 'P0001';
        end if;
        if new.status is distinct from 'open' then
            raise exception 'room_must_start_open' using errcode = 'P0001';
        end if;
        new.locked_at := null;
        new.submitted_at := null;
        new.archived_at := null;
        return new;
    end if;

    if new.id is distinct from old.id
       or new.host_user_id is distinct from old.host_user_id
       or new.room_code is distinct from old.room_code
       or new.created_at is distinct from old.created_at then
        raise exception 'immutable_room_fields' using errcode = '42501';
    end if;

    if new.status is distinct from old.status then
        if old.status = 'open' and new.status = 'locked' then
            select exists (
                select 1
                from public.orders o
                join public.order_items i on i.order_id = o.id
                where o.room_id = old.id
            )
            into v_has_items;

            if not v_has_items then
                raise exception 'empty_room_order' using errcode = 'P0001';
            end if;

            new.locked_at := coalesce(new.locked_at, now());
        elsif old.status = 'locked' and new.status = 'submitted' then
            select exists (
                select 1
                from public.orders o
                join public.order_items i on i.order_id = o.id
                where o.room_id = old.id
            )
            into v_has_items;

            if not v_has_items then
                raise exception 'empty_room_order' using errcode = 'P0001';
            end if;

            new.locked_at := coalesce(old.locked_at, now());
            new.submitted_at := coalesce(new.submitted_at, now());
        elsif old.status = 'open' and new.status = 'cancelled' then
            null;
        else
            raise exception 'invalid_room_status_transition' using errcode = 'P0001';
        end if;
    end if;

    if new.archived_at is distinct from old.archived_at then
        if old.status is distinct from 'submitted' or new.status is distinct from 'submitted' then
            raise exception 'room_not_submitted' using errcode = 'P0001';
        end if;
        if old.archived_at is not null then
            raise exception 'cannot_unarchive_room' using errcode = 'P0001';
        end if;
    end if;

    return new;
end;
$$;

revoke all on function public.enforce_order_room_integrity() from public, anon, authenticated;

-- ============================================================================
-- 3. Enforce least-privilege: revoke direct DELETE on order_items & order_rooms
--    Clients must use dedicated SECURITY DEFINER RPCs below.
-- ============================================================================
revoke delete on table public.order_items from public, anon, authenticated;
revoke delete on table public.order_rooms from public, anon, authenticated;

-- ============================================================================
-- 4. RPC create_private_order(p_items jsonb, p_payment_method text default 'cashier_sim')
--    Reuses public.orders (room_id IS NULL) and public.order_items so pricing triggers,
--    order_status_history, Live Brew Tracker queue, confirm_order_payment_sim, and
--    Sweet Rewards earn/reversal work identically to group orders.
-- ============================================================================
create or replace function public.create_private_order(
    p_items jsonb,
    p_payment_method text default 'cashier_sim'
)
returns table (
    order_id uuid,
    order_number text,
    status text,
    payment_status text,
    payment_method text,
    item_count integer,
    subtotal numeric,
    total_amount numeric
)
language plpgsql
security definer
set search_path = public, pg_temp
as $$
#variable_conflict use_column
declare
    v_uid uuid;
    v_method text;
    v_order public.orders%rowtype;
    v_order_number text;
    v_elem jsonb;
    v_menu_id_text text;
    v_menu_id uuid;
    v_qty_text text;
    v_qty integer;
    v_options jsonb;
    v_notes text;
    v_item_count integer;
begin
    v_uid := auth.uid();
    if v_uid is null then
        raise exception 'not_authenticated' using errcode = '42501';
    end if;

    if p_items is null or jsonb_typeof(p_items) <> 'array' then
        raise exception 'invalid_private_order_items' using errcode = 'P0001';
    end if;

    if jsonb_array_length(p_items) <= 0 then
        raise exception 'empty_private_order' using errcode = 'P0001';
    end if;

    if jsonb_array_length(p_items) > 50 then
        raise exception 'too_many_order_items' using errcode = 'P0001';
    end if;

    v_method := coalesce(nullif(trim(p_payment_method), ''), 'cashier_sim');
    if v_method not in ('cashier_sim', 'qris_sim', 'transfer_sim') then
        raise exception 'invalid_payment_method' using errcode = 'P0001';
    end if;

    v_order_number := 'SOLO-' || to_char(now() at time zone 'UTC', 'YYMMDDHH24MI') || '-' ||
                      upper(substr(replace(gen_random_uuid()::text, '-', ''), 1, 6));

    insert into public.orders (
        order_number,
        customer_id,
        room_id,
        status,
        payment_method,
        payment_status,
        subtotal,
        discount_amount,
        total_amount
    )
    values (
        v_order_number,
        v_uid,
        null,
        'Waiting',
        v_method,
        'pending',
        0,
        0,
        0
    )
    returning * into v_order;

    for v_elem in select * from jsonb_array_elements(p_items)
    loop
        if jsonb_typeof(v_elem) <> 'object' then
            raise exception 'invalid_private_order_item' using errcode = 'P0001';
        end if;

        v_menu_id_text := trim(coalesce(v_elem ->> 'menu_item_id', ''));
        if v_menu_id_text = '' then
            raise exception 'invalid_menu_item_id' using errcode = 'P0001';
        end if;

        begin
            v_menu_id := v_menu_id_text::uuid;
        exception when invalid_text_representation then
            raise exception 'invalid_menu_item_id' using errcode = 'P0001';
        end;

        v_qty_text := trim(coalesce(v_elem ->> 'quantity', ''));
        if v_qty_text !~ '^[1-9][0-9]?$' then
            raise exception 'Invalid item quantity: must be between 1 and 99' using errcode = 'P0001';
        end if;
        v_qty := v_qty_text::integer;

        v_options := case
            when v_elem -> 'options_snapshot' is null
                 or jsonb_typeof(v_elem -> 'options_snapshot') = 'null'
                then '[]'::jsonb
            else v_elem -> 'options_snapshot'
        end;
        v_notes := left(trim(coalesce(v_elem ->> 'notes', '')), 200);

        insert into public.order_items (
            order_id,
            menu_item_id,
            member_user_id,
            item_name_snapshot,
            unit_base_price,
            options_snapshot,
            options_extra_price,
            quantity,
            line_total,
            notes
        )
        values (
            v_order.id,
            v_menu_id,
            v_uid,
            '',
            0,
            v_options,
            0,
            v_qty,
            0,
            v_notes
        );
    end loop;

    select *
    into v_order
    from public.orders o
    where o.id = v_order.id;

    select coalesce(sum(i.quantity), 0)::integer
    into v_item_count
    from public.order_items i
    where i.order_id = v_order.id;

    if v_item_count <= 0 then
        raise exception 'empty_private_order' using errcode = 'P0001';
    end if;

    return query select
        v_order.id,
        v_order.order_number,
        v_order.status,
        v_order.payment_status,
        v_order.payment_method,
        v_item_count,
        v_order.subtotal,
        v_order.total_amount;
end;
$$;

revoke all on function public.create_private_order(jsonb, text) from public, anon, authenticated;
grant execute on function public.create_private_order(jsonb, text) to authenticated;

-- ============================================================================
-- 5. RPC delete_own_room_order_item(p_order_item_id uuid)
--    Allows a room member to remove ONLY their own item while room.status = 'open'
--    and order.status = 'Waiting'. Triggers recalculate orders.subtotal & total_amount.
-- ============================================================================
create or replace function public.delete_own_room_order_item(p_order_item_id uuid)
returns table (
    deleted_item_id uuid,
    order_id uuid,
    room_id uuid,
    remaining_item_count integer,
    order_subtotal numeric,
    order_total_amount numeric
)
language plpgsql
security definer
set search_path = public, pg_temp
as $$
#variable_conflict use_column
declare
    v_uid uuid;
    v_order_id uuid;
    v_pre_member_user_id uuid;
    v_room_id uuid;
    v_item public.order_items%rowtype;
    v_order public.orders%rowtype;
    v_room public.order_rooms%rowtype;
    v_remaining integer;
begin
    v_uid := auth.uid();
    if v_uid is null then
        raise exception 'not_authenticated' using errcode = '42501';
    end if;

    if p_order_item_id is null then
        raise exception 'invalid_request' using errcode = 'P0001';
    end if;

    select i.order_id, i.member_user_id, o.room_id
    into v_order_id, v_pre_member_user_id, v_room_id
    from public.order_items i
    join public.orders o on o.id = i.order_id
    where i.id = p_order_item_id;

    if not found then
        raise exception 'order_item_not_found' using errcode = 'P0001';
    end if;

    if v_pre_member_user_id is distinct from v_uid then
        raise exception 'forbidden_not_item_owner' using errcode = '42501';
    end if;

    if v_room_id is null then
        raise exception 'not_room_order_item' using errcode = 'P0001';
    end if;

    select *
    into v_room
    from public.order_rooms r
    where r.id = v_room_id
    for update;

    if not found then
        raise exception 'room_not_found' using errcode = 'P0001';
    end if;

    select *
    into v_order
    from public.orders o
    where o.id = v_order_id
    for update;

    if not found then
        raise exception 'order_not_found' using errcode = 'P0001';
    end if;

    select *
    into v_item
    from public.order_items i
    where i.id = p_order_item_id
    for update;

    if not found then
        raise exception 'order_item_not_found' using errcode = 'P0001';
    end if;

    if v_room.status <> 'open' then
        raise exception 'room_not_open' using errcode = 'P0001';
    end if;

    if v_order.room_id is distinct from v_room.id then
        raise exception 'not_room_order_item' using errcode = 'P0001';
    end if;

    if v_order.status <> 'Waiting' or v_order.payment_status <> 'pending' then
        raise exception 'order_not_editable' using errcode = 'P0001';
    end if;

    if v_item.member_user_id is distinct from v_uid then
        raise exception 'forbidden_not_item_owner' using errcode = '42501';
    end if;

    delete from public.order_items
    where id = v_item.id;

    select *
    into v_order
    from public.orders o
    where o.id = v_order.id;

    select coalesce(sum(i.quantity), 0)::integer
    into v_remaining
    from public.order_items i
    where i.order_id = v_order.id;

    return query select
        v_item.id,
        v_order.id,
        v_room.id,
        v_remaining,
        v_order.subtotal,
        v_order.total_amount;
end;
$$;

revoke all on function public.delete_own_room_order_item(uuid) from public, anon, authenticated;
grant execute on function public.delete_own_room_order_item(uuid) to authenticated;

-- ============================================================================
-- 6. RPC cancel_order_room(p_room_id uuid)
--    Host-only. Cancels an OPEN room and marks any pending parent order payment_status = 'cancelled'
--    without deleting recorded orders or status history.
-- ============================================================================
create or replace function public.cancel_order_room(p_room_id uuid)
returns table (
    room_id uuid,
    status text,
    cancelled_order_id uuid
)
language plpgsql
security definer
set search_path = public, pg_temp
as $$
#variable_conflict use_column
declare
    v_uid uuid;
    v_room public.order_rooms%rowtype;
    v_order public.orders%rowtype;
    v_cancelled_order_id uuid := null;
begin
    v_uid := auth.uid();
    if v_uid is null then
        raise exception 'not_authenticated' using errcode = '42501';
    end if;

    if p_room_id is null then
        raise exception 'invalid_request' using errcode = 'P0001';
    end if;

    select *
    into v_room
    from public.order_rooms r
    where r.id = p_room_id
    for update;

    if not found then
        raise exception 'room_not_found' using errcode = 'P0001';
    end if;

    if v_room.host_user_id is distinct from v_uid then
        raise exception 'forbidden_host_only' using errcode = '42501';
    end if;

    if v_room.status <> 'open' then
        raise exception 'room_not_open' using errcode = 'P0001';
    end if;

    update public.order_rooms r
    set status = 'cancelled'
    where r.id = v_room.id
    returning * into v_room;

    select *
    into v_order
    from public.orders o
    where o.room_id = v_room.id
    order by o.created_at asc
    limit 1
    for update;

    if found and v_order.payment_status = 'pending' then
        update public.orders o
        set payment_status = 'cancelled'
        where o.id = v_order.id
        returning o.id into v_cancelled_order_id;
    elsif found then
        v_cancelled_order_id := v_order.id;
    end if;

    return query select
        v_room.id,
        v_room.status,
        v_cancelled_order_id;
end;
$$;

revoke all on function public.cancel_order_room(uuid) from public, anon, authenticated;
grant execute on function public.cancel_order_room(uuid) to authenticated;

-- ============================================================================
-- 7. RPC archive_order_room(p_room_id uuid)
--    Host-only. Archives a submitted room whose parent order has reached 'Completed'.
--    Idempotent on already-archived rooms. Preserves order & transaction records.
-- ============================================================================
create or replace function public.archive_order_room(p_room_id uuid)
returns table (
    room_id uuid,
    status text,
    archived_at timestamptz,
    already_archived boolean
)
language plpgsql
security definer
set search_path = public, pg_temp
as $$
#variable_conflict use_column
declare
    v_uid uuid;
    v_room public.order_rooms%rowtype;
    v_order public.orders%rowtype;
begin
    v_uid := auth.uid();
    if v_uid is null then
        raise exception 'not_authenticated' using errcode = '42501';
    end if;

    if p_room_id is null then
        raise exception 'invalid_request' using errcode = 'P0001';
    end if;

    select *
    into v_room
    from public.order_rooms r
    where r.id = p_room_id
    for update;

    if not found then
        raise exception 'room_not_found' using errcode = 'P0001';
    end if;

    if v_room.host_user_id is distinct from v_uid then
        raise exception 'forbidden_host_only' using errcode = '42501';
    end if;

    if v_room.status <> 'submitted' then
        raise exception 'room_not_submitted' using errcode = 'P0001';
    end if;

    select *
    into v_order
    from public.orders o
    where o.room_id = v_room.id
    order by o.created_at asc
    limit 1
    for update;

    if not found then
        raise exception 'room_order_not_found' using errcode = 'P0001';
    end if;

    if v_order.status <> 'Completed' then
        raise exception 'room_order_not_completed' using errcode = 'P0001';
    end if;

    if v_room.archived_at is not null then
        return query select
            v_room.id,
            v_room.status,
            v_room.archived_at,
            true;
        return;
    end if;

    update public.order_rooms r
    set archived_at = now()
    where r.id = v_room.id
    returning * into v_room;

    return query select
        v_room.id,
        v_room.status,
        v_room.archived_at,
        false;
end;
$$;

revoke all on function public.archive_order_room(uuid) from public, anon, authenticated;
grant execute on function public.archive_order_room(uuid) to authenticated;

-- ============================================================================
-- 8. RPC delete_empty_order_room(p_room_id uuid)
--    Host-only. Permanently deletes a room ONLY when it is open/cancelled,
--    has zero orders, zero items, zero reward transactions, and no other joined members.
-- ============================================================================
create or replace function public.delete_empty_order_room(p_room_id uuid)
returns table (
    deleted_room_id uuid,
    room_code text
)
language plpgsql
security definer
set search_path = public, pg_temp
as $$
#variable_conflict use_column
declare
    v_uid uuid;
    v_room public.order_rooms%rowtype;
begin
    v_uid := auth.uid();
    if v_uid is null then
        raise exception 'not_authenticated' using errcode = '42501';
    end if;

    if p_room_id is null then
        raise exception 'invalid_request' using errcode = 'P0001';
    end if;

    select *
    into v_room
    from public.order_rooms r
    where r.id = p_room_id
    for update;

    if not found then
        raise exception 'room_not_found' using errcode = 'P0001';
    end if;

    if v_room.host_user_id is distinct from v_uid then
        raise exception 'forbidden_host_only' using errcode = '42501';
    end if;

    if v_room.status not in ('open', 'cancelled') then
        raise exception 'room_cannot_be_deleted_status' using errcode = 'P0001';
    end if;

    if exists (select 1 from public.orders o where o.room_id = v_room.id) then
        raise exception 'room_has_related_orders' using errcode = 'P0001';
    end if;

    if exists (
        select 1
        from public.order_items oi
        join public.orders o on o.id = oi.order_id
        where o.room_id = v_room.id
    ) then
        raise exception 'room_has_related_orders' using errcode = 'P0001';
    end if;

    if exists (
        select 1
        from public.room_members rm
        where rm.room_id = v_room.id
          and rm.user_id is distinct from v_room.host_user_id
    ) then
        raise exception 'room_has_other_members' using errcode = 'P0001';
    end if;

    delete from public.order_rooms
    where id = v_room.id;

    return query select
        v_room.id,
        v_room.room_code;
end;
$$;

revoke all on function public.delete_empty_order_room(uuid) from public, anon, authenticated;
grant execute on function public.delete_empty_order_room(uuid) to authenticated;
