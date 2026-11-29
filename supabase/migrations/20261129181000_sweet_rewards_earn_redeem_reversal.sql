-- Migration: Sweet Rewards Club - earn trigger (1 pt / Rp5,000), auditable reversal RPC, and atomic redeem_reward RPC
-- STATUS: LOCAL DRAFT / PENDING APPROVAL. Do not apply to Production without project owner sign-off.
-- Supersedes draft 20261128_sweet_rewards_redeem_rpc.sql. Non-destructive and idempotent.
-- Policy rules baked into server logic:
--   1. Earn rate: floor(total_amount / 5000) based on after-discount total_amount.
--   2. Earn trigger: fires ONLY when BOTH payment_status = 'paid_sim' AND status = 'Completed', regardless of update order.
--   3. Idempotent earn: uq_reward_earn_per_order prevents duplicate earn per order.
--   4. Append-only ledger: direct INSERT/UPDATE/DELETE on reward_transactions are revoked and blocked by trigger.
--   5. Auditable reversal: Admin-only RPC reverse_reward_earn references source_transaction_id, logs reason/source/actor/timestamp,
--      prevents double reversal, and is the ONLY legitimate path that can produce a negative balance.
--   6. Redeem safety: serialized per user account via pg_advisory_xact_lock + row lock on reward_catalog;
--      blocks negative balance ('negative_balance') and insufficient balance ('insufficient_points').

-- 1. Ledger columns & idempotency / audit indexes
alter table public.reward_transactions
    add column if not exists request_id uuid,
    add column if not exists source_transaction_id uuid references public.reward_transactions(id) on delete restrict,
    add column if not exists reversal_reason text not null default '',
    add column if not exists reversal_source text not null default '',
    add column if not exists actor_user_id uuid references public.profiles(id) on delete restrict;

-- Replace any existing ON DELETE CASCADE / SET NULL foreign keys on reward_transactions with ON DELETE RESTRICT
-- so schema referential actions stay 100% consistent with the append-only immutability trigger.
do $$
declare
    v_fk record;
begin
    for v_fk in
        select c.conname, a.attname, pg_get_constraintdef(c.oid) as condef
        from pg_constraint c
        join pg_attribute a
          on a.attrelid = c.conrelid
         and a.attnum = any(c.conkey)
        where c.conrelid = 'public.reward_transactions'::regclass
          and c.contype = 'f'
          and c.confdeltype <> 'r'
          and a.attname in ('user_id', 'order_id', 'reward_id', 'actor_user_id')
    loop
        execute format('alter table public.reward_transactions drop constraint if exists %I', v_fk.conname);

        if v_fk.attname = 'user_id' then
            alter table public.reward_transactions
                add constraint fk_reward_transactions_user
                foreign key (user_id) references public.profiles(id) on delete restrict;
        elsif v_fk.attname = 'order_id' then
            alter table public.reward_transactions
                add constraint fk_reward_transactions_order
                foreign key (order_id) references public.orders(id) on delete restrict;
        elsif v_fk.attname = 'reward_id' then
            alter table public.reward_transactions
                add constraint fk_reward_transactions_reward
                foreign key (reward_id) references public.reward_catalog(id) on delete restrict;
        elsif v_fk.attname = 'actor_user_id' then
            alter table public.reward_transactions
                add constraint fk_reward_transactions_actor
                foreign key (actor_user_id) references public.profiles(id) on delete restrict;
        end if;
    end loop;
end;
$$;

create unique index if not exists uq_reward_redeem_request
    on public.reward_transactions (user_id, request_id)
    where request_id is not null;

create unique index if not exists uq_reward_reversal_per_source_tx
    on public.reward_transactions (source_transaction_id)
    where tx_type = 'adjust' and source_transaction_id is not null;

create unique index if not exists uq_reward_reversal_per_order
    on public.reward_transactions (order_id)
    where tx_type = 'adjust' and order_id is not null;

-- 2. Enforce strictly append-only ledger privileges and immutability trigger
revoke all on table public.reward_transactions from public, anon, authenticated;
grant select on table public.reward_transactions to authenticated;

create or replace function public.prevent_reward_transaction_mutation()
returns trigger
language plpgsql
security definer
set search_path = public, pg_temp
as $$
begin
    raise exception 'reward_transactions ledger is append-only; use reverse_reward_earn for corrections' using errcode = '42501';
end;
$$;

revoke all on function public.prevent_reward_transaction_mutation() from public, anon, authenticated;

drop trigger if exists trg_reward_transactions_immutable on public.reward_transactions;
create trigger trg_reward_transactions_immutable
before update or delete on public.reward_transactions
for each row execute function public.prevent_reward_transaction_mutation();

-- 3. Internal earn function (NOT callable by clients) & trigger on orders
create or replace function public.award_points_for_order(p_order_id uuid)
returns integer
language plpgsql
security definer
set search_path = public, pg_temp
as $$
declare
    v_order public.orders%rowtype;
    v_points integer;
    v_inserted integer := 0;
begin
    if p_order_id is null then
        return 0;
    end if;

    perform pg_advisory_xact_lock(hashtextextended('reward_earn:' || p_order_id::text, 0));

    select *
    into v_order
    from public.orders o
    where o.id = p_order_id;

    if not found
       or v_order.customer_id is null
       or v_order.payment_status <> 'paid_sim'
       or v_order.status <> 'Completed'
       or coalesce(v_order.total_amount, 0) <= 0 then
        return 0;
    end if;

    perform pg_advisory_xact_lock(hashtextextended('reward_account:' || v_order.customer_id::text, 0));

    v_points := floor(v_order.total_amount / 5000)::integer;
    if v_points <= 0 then
        return 0;
    end if;

    insert into public.reward_transactions (
        user_id,
        order_id,
        tx_type,
        points_delta,
        description,
        actor_user_id
    )
    values (
        v_order.customer_id,
        v_order.id,
        'earn',
        v_points,
        'Poin dari order ' || coalesce(nullif(trim(v_order.order_number), ''), v_order.id::text),
        auth.uid()
    )
    on conflict (order_id) where tx_type = 'earn' and order_id is not null do nothing;

    get diagnostics v_inserted = row_count;
    if v_inserted > 0 then
        return v_points;
    end if;
    return 0;
end;
$$;

revoke all on function public.award_points_for_order(uuid) from public, anon, authenticated;

create or replace function public.handle_order_reward_earn_trigger()
returns trigger
language plpgsql
security definer
set search_path = public, pg_temp
as $$
begin
    if new.payment_status = 'paid_sim' and new.status = 'Completed' then
        perform public.award_points_for_order(new.id);
    end if;
    return new;
end;
$$;

revoke all on function public.handle_order_reward_earn_trigger() from public, anon, authenticated;

drop trigger if exists trg_orders_award_reward_points on public.orders;
create trigger trg_orders_award_reward_points
after update of status, payment_status on public.orders
for each row
when (new.payment_status = 'paid_sim' and new.status = 'Completed')
execute function public.handle_order_reward_earn_trigger();

-- 4. Admin-only auditable reversal RPC (allows negative balance only via legitimate reversal)
create or replace function public.reverse_reward_earn(
    p_source_tx_id uuid,
    p_reason text,
    p_source text default 'admin_adjustment'
)
returns table (
    reversal_id uuid,
    source_transaction_id uuid,
    user_id uuid,
    points_delta integer,
    balance_after bigint,
    already_reversed boolean
)
language plpgsql
security definer
set search_path = public, pg_temp
as $$
#variable_conflict use_column
declare
    v_actor_id uuid;
    v_src public.reward_transactions%rowtype;
    v_existing public.reward_transactions%rowtype;
    v_reason text;
    v_source text;
    v_balance bigint;
    v_rev_id uuid;
begin
    v_actor_id := auth.uid();
    if v_actor_id is null then
        raise exception 'not_authenticated' using errcode = '42501';
    end if;

    if not public.is_admin() then
        raise exception 'forbidden_admin_only' using errcode = '42501';
    end if;

    v_reason := trim(coalesce(p_reason, ''));
    v_source := coalesce(nullif(trim(p_source), ''), 'admin_adjustment');
    if p_source_tx_id is null or char_length(v_reason) < 5 then
        raise exception 'invalid_reversal_request' using errcode = 'P0001';
    end if;

    select *
    into v_src
    from public.reward_transactions t
    where t.id = p_source_tx_id;

    if not found then
        raise exception 'source_transaction_not_found' using errcode = 'P0001';
    end if;

    if v_src.tx_type <> 'earn' or v_src.points_delta <= 0 then
        raise exception 'source_transaction_not_earnable' using errcode = 'P0001';
    end if;

    perform pg_advisory_xact_lock(hashtextextended('reward_account:' || v_src.user_id::text, 0));

    select *
    into v_existing
    from public.reward_transactions t
    where t.tx_type = 'adjust'
      and (
          t.source_transaction_id = v_src.id
          or (v_src.order_id is not null and t.order_id = v_src.order_id)
      )
    limit 1;

    if found then
        select coalesce(sum(t.points_delta), 0)
        into v_balance
        from public.reward_transactions t
        where t.user_id = v_src.user_id;

        return query select
            v_existing.id,
            v_src.id,
            v_src.user_id,
            v_existing.points_delta,
            v_balance,
            true;
        return;
    end if;

    insert into public.reward_transactions (
        user_id,
        order_id,
        reward_id,
        tx_type,
        points_delta,
        description,
        source_transaction_id,
        reversal_reason,
        reversal_source,
        actor_user_id
    )
    values (
        v_src.user_id,
        v_src.order_id,
        null,
        'adjust',
        -v_src.points_delta,
        'Reversal poin (' || v_source || '): ' || v_reason,
        v_src.id,
        v_reason,
        v_source,
        v_actor_id
    )
    returning id into v_rev_id;

    select coalesce(sum(t.points_delta), 0)
    into v_balance
    from public.reward_transactions t
    where t.user_id = v_src.user_id;

    return query select
        v_rev_id,
        v_src.id,
        v_src.user_id,
        -v_src.points_delta,
        v_balance,
        false;
end;
$$;

revoke all on function public.reverse_reward_earn(uuid, text, text) from public, anon, authenticated;
grant execute on function public.reverse_reward_earn(uuid, text, text) to authenticated;

-- 5. Atomic & idempotent redeem_reward RPC (blocks negative or insufficient balance)
create or replace function public.redeem_reward(p_reward_id uuid, p_request_id uuid)
returns table (
    transaction_id uuid,
    reward_id uuid,
    reward_title text,
    points_spent integer,
    balance_after bigint,
    stock_after integer,
    already_processed boolean
)
language plpgsql
security definer
set search_path = public, pg_temp
as $$
#variable_conflict use_column
declare
    v_user_id uuid;
    v_reward public.reward_catalog%rowtype;
    v_existing public.reward_transactions%rowtype;
    v_balance bigint;
    v_tx_id uuid;
    v_stock integer;
begin
    v_user_id := auth.uid();
    if v_user_id is null then
        raise exception 'not_authenticated' using errcode = 'P0001';
    end if;

    if p_reward_id is null or p_request_id is null then
        raise exception 'invalid_request' using errcode = 'P0001';
    end if;

    -- Serialize account mutations (earn/redeem/reversal) per user account.
    perform pg_advisory_xact_lock(hashtextextended('reward_account:' || v_user_id::text, 0));

    -- Idempotency retry check: same (user_id, request_id) returns original result without writing again.
    select *
    into v_existing
    from public.reward_transactions t
    where t.user_id = v_user_id
      and t.request_id = p_request_id;

    if found then
        if v_existing.tx_type <> 'redeem' or v_existing.reward_id is distinct from p_reward_id then
            raise exception 'invalid_request' using errcode = 'P0001';
        end if;

        select * into v_reward from public.reward_catalog c where c.id = v_existing.reward_id;

        select coalesce(sum(t.points_delta), 0)
        into v_balance
        from public.reward_transactions t
        where t.user_id = v_user_id;

        return query select
            v_existing.id,
            v_existing.reward_id,
            coalesce(v_reward.title, ''),
            -v_existing.points_delta,
            v_balance,
            v_reward.stock_qty,
            true;
        return;
    end if;

    -- Lock catalog row so stock cannot be oversold concurrently across accounts.
    select *
    into v_reward
    from public.reward_catalog c
    where c.id = p_reward_id
    for update;

    if not found then
        raise exception 'reward_not_found' using errcode = 'P0001';
    end if;

    if not v_reward.is_available then
        raise exception 'reward_unavailable' using errcode = 'P0001';
    end if;

    if v_reward.stock_qty is not null and v_reward.stock_qty <= 0 then
        raise exception 'out_of_stock' using errcode = 'P0001';
    end if;

    select coalesce(sum(t.points_delta), 0)
    into v_balance
    from public.reward_transactions t
    where t.user_id = v_user_id;

    if v_balance < 0 then
        raise exception 'negative_balance' using errcode = 'P0001';
    end if;

    if v_balance < v_reward.points_cost then
        raise exception 'insufficient_points' using errcode = 'P0001';
    end if;

    if v_reward.stock_qty is not null then
        update public.reward_catalog c
        set stock_qty = c.stock_qty - 1
        where c.id = v_reward.id
        returning c.stock_qty into v_stock;
    end if;

    insert into public.reward_transactions (
        user_id,
        reward_id,
        tx_type,
        points_delta,
        description,
        request_id,
        actor_user_id
    )
    values (
        v_user_id,
        v_reward.id,
        'redeem',
        -v_reward.points_cost,
        'Penukaran reward: ' || v_reward.title,
        p_request_id,
        v_user_id
    )
    returning id into v_tx_id;

    return query select
        v_tx_id,
        v_reward.id,
        v_reward.title,
        v_reward.points_cost,
        v_balance - v_reward.points_cost,
        v_stock,
        false;
end;
$$;

revoke all on function public.redeem_reward(uuid, uuid) from public, anon, authenticated;
grant execute on function public.redeem_reward(uuid, uuid) to authenticated;
