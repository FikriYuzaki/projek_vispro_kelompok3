-- Migration: Harden and enable public.redeem_reward(uuid, uuid) for Sweet Rewards Club
-- Non-destructive and idempotent. Enforces authenticated user identity, server-side point
-- balance validation, advisory + row locks, atomic ledger write, and strict privilege boundaries.

create or replace function public.redeem_reward(
    p_reward_id uuid,
    p_request_id uuid
)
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

    -- Defense-in-depth: never allow zero or negative cost redemption even if constraints change.
    if v_reward.points_cost is null or v_reward.points_cost <= 0 then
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

-- Enforce minimal table grants for Sweet Rewards tables (RLS remains enabled on both).
alter table public.reward_catalog enable row level security;
alter table public.reward_transactions enable row level security;

revoke all on table public.reward_catalog from public, anon, authenticated;
grant select on table public.reward_catalog to anon, authenticated;
grant insert, update, delete on table public.reward_catalog to authenticated;

revoke all on table public.reward_transactions from public, anon, authenticated;
grant select on table public.reward_transactions to authenticated;

-- Re-enable client redemption ONLY for authenticated sessions (PUBLIC and anon stay denied).
revoke all on function public.redeem_reward(uuid, uuid) from public, anon, authenticated;
grant execute on function public.redeem_reward(uuid, uuid) to authenticated;

-- Clean up temporary disabled notice from initial seeded reward descriptions.
update public.reward_catalog
set description = trim(replace(description, ' Penukaran sementara belum diaktifkan.', ''))
where description like '%Penukaran sementara belum diaktifkan.%';
