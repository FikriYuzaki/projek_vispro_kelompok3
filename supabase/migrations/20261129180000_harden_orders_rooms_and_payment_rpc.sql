-- Migration: Harden order_rooms, orders INSERT/totals, submit_room_order RPC, and confirm_order_payment_sim RPC
-- STATUS: LOCAL DRAFT / PENDING APPROVAL. Do not apply to Production without project owner sign-off.
-- Non-destructive and idempotent. Safe to run after 20261129142000_restrict_orders_update_columns.sql.

-- 1. Enforce case-insensitive uniqueness on order_rooms.room_code after normalizing.
create unique index if not exists uq_order_rooms_room_code_upper
    on public.order_rooms (upper(trim(room_code)));

-- 2. Enforce order_rooms integrity & state machine (open -> locked -> submitted, or open -> cancelled).
--    Blocks unlocking a locked room, mutating room_code / host_user_id / created_at, or changing terminal states.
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

    return new;
end;
$$;

revoke all on function public.enforce_order_room_integrity() from public, anon, authenticated;

drop trigger if exists trg_order_rooms_enforce_integrity on public.order_rooms;
create trigger trg_order_rooms_enforce_integrity
before insert or update on public.order_rooms
for each row execute function public.enforce_order_room_integrity();

-- 3. Enforce strict defaults and room membership on direct INSERT into public.orders.
--    Customers cannot forge status <> 'Waiting', payment_status = 'paid_sim', or arbitrary amounts,
--    and cannot attach an order to a locked/foreign room.
create or replace function public.enforce_order_insert_defaults()
returns trigger
language plpgsql
security definer
set search_path = public, pg_temp
as $$
declare
    v_room public.order_rooms%rowtype;
begin
    if auth.uid() is null then
        raise exception 'not_authenticated' using errcode = '42501';
    end if;

    if new.customer_id is distinct from auth.uid() and not public.is_staff() then
        raise exception 'invalid_order_customer' using errcode = '42501';
    end if;

    if new.status is distinct from 'Waiting' then
        raise exception 'order_must_start_waiting' using errcode = 'P0001';
    end if;

    if new.payment_status is distinct from 'pending' then
        raise exception 'order_must_start_pending' using errcode = 'P0001';
    end if;

    if coalesce(new.subtotal, 0) <> 0
       or coalesce(new.discount_amount, 0) <> 0
       or coalesce(new.total_amount, 0) <> 0 then
        raise exception 'order_totals_must_start_zero' using errcode = 'P0001';
    end if;

    if new.room_id is not null then
        select *
        into v_room
        from public.order_rooms r
        where r.id = new.room_id
        for update;

        if not found then
            raise exception 'room_not_found' using errcode = 'P0001';
        end if;

        if v_room.status <> 'open' then
            raise exception 'room_not_open' using errcode = 'P0001';
        end if;

        if not public.is_room_member(new.room_id) and not public.is_staff() then
            raise exception 'not_room_member' using errcode = '42501';
        end if;
    end if;

    return new;
end;
$$;

revoke all on function public.enforce_order_insert_defaults() from public, anon, authenticated;

drop trigger if exists trg_orders_enforce_insert_defaults on public.orders;
create trigger trg_orders_enforce_insert_defaults
before insert on public.orders
for each row execute function public.enforce_order_insert_defaults();

-- 4. Ensure total_amount stays consistent with subtotal - discount_amount.
do $$
begin
    if not exists (
        select 1
        from pg_constraint
        where conname = 'chk_orders_total_matches_subtotal_discount'
          and conrelid = 'public.orders'::regclass
    ) then
        alter table public.orders
            add constraint chk_orders_total_matches_subtotal_discount
            check (total_amount = greatest(0, subtotal - discount_amount));
    end if;
end;
$$;

-- 5. Staff visibility helper + RLS policies across orders, order_items, and order_status_history:
--    Solo orders (room_id IS NULL) are immediately visible to Staff.
--    Group room orders (room_id IS NOT NULL) become visible/updatable to Staff ONLY after room.status = 'submitted'.
--    Customers and room members retain read access to their own / room orders as before.
create or replace function public.is_order_ready_for_staff(p_room_id uuid)
returns boolean
language sql
stable
security definer
set search_path = public, pg_temp
as $$
    select p_room_id is null
        or exists (
            select 1
            from public.order_rooms r
            where r.id = p_room_id
              and r.status = 'submitted'
        );
$$;

revoke all on function public.is_order_ready_for_staff(uuid) from public, anon;
grant execute on function public.is_order_ready_for_staff(uuid) to authenticated;

drop policy if exists "orders_owner_room_or_staff_read" on public.orders;
create policy "orders_owner_room_or_staff_read"
on public.orders
for select
to authenticated
using (
    customer_id = auth.uid()
    or (room_id is not null and public.is_room_member(room_id))
    or (public.is_staff() and public.is_order_ready_for_staff(room_id))
);

drop policy if exists "orders_staff_update" on public.orders;
create policy "orders_staff_update"
on public.orders
for update
to authenticated
using (public.is_staff() and public.is_order_ready_for_staff(room_id))
with check (public.is_staff() and public.is_order_ready_for_staff(room_id));

drop policy if exists "order_items_owner_room_or_staff_read" on public.order_items;
create policy "order_items_owner_room_or_staff_read"
on public.order_items
for select
to authenticated
using (
    exists (
        select 1
        from public.orders o
        where o.id = order_id
          and (
              o.customer_id = auth.uid()
              or (o.room_id is not null and public.is_room_member(o.room_id))
              or (public.is_staff() and public.is_order_ready_for_staff(o.room_id))
          )
    )
);

drop policy if exists "order_status_history_read" on public.order_status_history;
create policy "order_status_history_read"
on public.order_status_history
for select
to authenticated
using (
    exists (
        select 1
        from public.orders o
        where o.id = order_id
          and (
              o.customer_id = auth.uid()
              or (o.room_id is not null and public.is_room_member(o.room_id))
              or (public.is_staff() and public.is_order_ready_for_staff(o.room_id))
          )
    )
);

-- 5b. Lock down direct UPDATE on order_rooms so authenticated clients can only lock/cancel OPEN rooms,
--     and can NEVER set status = 'submitted' directly (even by spoofing any GUC); ONLY SECURITY DEFINER
--     RPC submit_room_order() can transition locked -> submitted.
drop policy if exists "order_rooms_host_or_staff_update" on public.order_rooms;
create policy "order_rooms_host_or_staff_update"
on public.order_rooms
for update
to authenticated
using (
    (host_user_id = auth.uid() or public.is_staff())
    and status = 'open'
)
with check (
    (host_user_id = auth.uid() or public.is_staff())
    and status in ('open', 'locked', 'cancelled')
);

-- 5c. Align order_items INSERT RLS so even Staff cannot insert items into non-open rooms.
drop policy if exists "order_items_owner_or_room_insert" on public.order_items;
create policy "order_items_owner_or_room_insert"
on public.order_items
for insert
to authenticated
with check (
    exists (
        select 1
        from public.orders o
        where o.id = order_id
          and o.status = 'Waiting'
          and (
              (
                  o.room_id is null
                  and (o.customer_id = auth.uid() or public.is_staff())
              )
              or exists (
                  select 1
                  from public.order_rooms r
                  where r.id = o.room_id
                    and r.status = 'open'
                    and (
                        (
                            public.is_room_member(r.id)
                            and (member_user_id is null or member_user_id = auth.uid())
                        )
                        or public.is_staff()
                    )
              )
          )
    )
);

-- 6. RPC submit_room_order: finalizes a locked Friends Order Room into submitted state.
--    Host or Staff can call; requires room.status = 'locked' and >= 1 order_item; idempotent on repeat calls.
create or replace function public.submit_room_order(p_room_id uuid)
returns table (
    room_id uuid,
    order_id uuid,
    order_number text,
    room_status text,
    order_status text,
    item_count integer,
    total_amount numeric,
    already_submitted boolean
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
    v_item_count integer;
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

    if v_room.host_user_id is distinct from v_uid and not public.is_staff() then
        raise exception 'forbidden_host_or_staff_only' using errcode = '42501';
    end if;

    select *
    into v_order
    from public.orders o
    where o.room_id = v_room.id
    order by o.created_at asc
    limit 1
    for update;

    if not found then
        raise exception 'empty_room_order' using errcode = 'P0001';
    end if;

    select coalesce(sum(i.quantity), 0)::integer
    into v_item_count
    from public.order_items i
    where i.order_id = v_order.id;

    if v_item_count <= 0 then
        raise exception 'empty_room_order' using errcode = 'P0001';
    end if;

    if v_room.status = 'submitted' then
        return query select
            v_room.id,
            v_order.id,
            v_order.order_number,
            v_room.status,
            v_order.status,
            v_item_count,
            v_order.total_amount,
            true;
        return;
    end if;

    if v_room.status <> 'locked' then
        raise exception 'room_must_be_locked' using errcode = 'P0001';
    end if;

    update public.order_rooms r
    set status = 'submitted',
        submitted_at = now()
    where r.id = v_room.id
    returning * into v_room;

    -- Emit an orders UPDATE event after room becomes 'submitted' so Staff Realtime picks up the newly submitted order.
    update public.orders o
    set updated_at = now()
    where o.id = v_order.id
    returning * into v_order;

    return query select
        v_room.id,
        v_order.id,
        v_order.order_number,
        v_room.status,
        v_order.status,
        v_item_count,
        v_order.total_amount,
        false;
end;
$$;

revoke all on function public.submit_room_order(uuid) from public, anon, authenticated;
grant execute on function public.submit_room_order(uuid) to authenticated;

-- 7. RPC confirm_order_payment_sim: Staff/Admin-only simulation payment confirmation.
--    Keeps direct UPDATE(payment_status) revoked from authenticated while providing an idempotent write path.
create or replace function public.confirm_order_payment_sim(
    p_order_id uuid,
    p_payment_method text default 'cashier_sim'
)
returns table (
    order_id uuid,
    order_number text,
    payment_status text,
    payment_method text,
    order_status text,
    total_amount numeric,
    already_paid boolean
)
language plpgsql
security definer
set search_path = public, pg_temp
as $$
#variable_conflict use_column
declare
    v_uid uuid;
    v_order public.orders%rowtype;
    v_method text;
begin
    v_uid := auth.uid();
    if v_uid is null then
        raise exception 'not_authenticated' using errcode = '42501';
    end if;

    if not public.is_staff() then
        raise exception 'forbidden_staff_only' using errcode = '42501';
    end if;

    if p_order_id is null then
        raise exception 'invalid_request' using errcode = 'P0001';
    end if;

    v_method := coalesce(nullif(trim(p_payment_method), ''), 'cashier_sim');
    if v_method not in ('cashier_sim', 'qris_sim', 'transfer_sim') then
        raise exception 'invalid_payment_method' using errcode = 'P0001';
    end if;

    select *
    into v_order
    from public.orders o
    where o.id = p_order_id
    for update;

    if not found then
        raise exception 'order_not_found' using errcode = 'P0001';
    end if;

    if v_order.room_id is not null and not public.is_order_ready_for_staff(v_order.room_id) then
        raise exception 'room_not_submitted' using errcode = 'P0001';
    end if;

    if v_order.payment_status = 'cancelled' then
        raise exception 'order_payment_cancelled' using errcode = 'P0001';
    end if;

    if coalesce(v_order.total_amount, 0) <= 0 then
        raise exception 'order_total_invalid' using errcode = 'P0001';
    end if;

    if v_order.payment_status = 'paid_sim' then
        return query select
            v_order.id,
            v_order.order_number,
            v_order.payment_status,
            v_order.payment_method,
            v_order.status,
            v_order.total_amount,
            true;
        return;
    end if;

    update public.orders o
    set payment_status = 'paid_sim',
        payment_method = v_method
    where o.id = v_order.id
    returning * into v_order;

    return query select
        v_order.id,
        v_order.order_number,
        v_order.payment_status,
        v_order.payment_method,
        v_order.status,
        v_order.total_amount,
        false;
end;
$$;

revoke all on function public.confirm_order_payment_sim(uuid, text) from public, anon, authenticated;
grant execute on function public.confirm_order_payment_sim(uuid, text) to authenticated;
