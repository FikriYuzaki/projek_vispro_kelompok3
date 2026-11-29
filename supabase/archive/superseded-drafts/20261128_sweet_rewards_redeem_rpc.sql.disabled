-- Migration: Sweet Rewards Club - atomic redeem_reward RPC
-- STATUS: PROPOSAL. Do not apply to the shared Supabase project before Fikri has reviewed and approved it.
-- Non-destructive and idempotent. Does not touch the baseline schema.sql or earlier migrations.
--
-- Reason:
--   reward_transactions is read-only for authenticated clients (no INSERT/UPDATE/DELETE grant), and the
--   stock decrement plus ledger insert must be one transaction. A SECURITY DEFINER function is the only
--   write path; clients get EXECUTE on that function and nothing else.
--
-- Contract:
--   redeem_reward(p_reward_id uuid, p_request_id uuid)
--   returns one row: transaction_id, reward_id, reward_title, points_spent, balance_after,
--                    stock_after, already_processed
--   Errors (raise exception, SQLSTATE P0001, message is the code):
--     not_authenticated, invalid_request, reward_not_found, reward_unavailable,
--     out_of_stock, insufficient_points
--   p_request_id is generated once per user confirmation by the client. Re-sending the same
--   (user, request_id) returns the original transaction with already_processed = true and changes nothing.
--
-- Rollback:
--   drop function if exists public.redeem_reward(uuid, uuid);
--   drop index if exists public.uq_reward_redeem_request;
--   alter table public.reward_transactions drop column if exists request_id;
--   (dropping the column discards stored request ids; ledger rows themselves are untouched)

-- 1. Idempotency key on the ledger. Nullable so existing rows and earn/adjust rows are unaffected.
alter table public.reward_transactions
    add column if not exists request_id uuid;

create unique index if not exists uq_reward_redeem_request
    on public.reward_transactions (user_id, request_id)
    where request_id is not null;

-- 2. Redeem function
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

    -- Serialize every redeem of the same account, so two concurrent requests cannot both pass the
    -- balance check. The lock is released automatically at commit or rollback.
    perform pg_advisory_xact_lock(hashtextextended('reward_redeem:' || v_user_id::text, 0));

    -- Retry / double-click: return the original result without writing anything.
    select * into v_existing
    from public.reward_transactions t
    where t.user_id = v_user_id
      and t.request_id = p_request_id;

    if found then
        if v_existing.tx_type <> 'redeem' or v_existing.reward_id is distinct from p_reward_id then
            raise exception 'invalid_request' using errcode = 'P0001';
        end if;

        select * into v_reward from public.reward_catalog c where c.id = v_existing.reward_id;

        select coalesce(sum(t.points_delta), 0) into v_balance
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

    -- Row lock on the reward serializes stock changes across different accounts.
    select * into v_reward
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

    select coalesce(sum(t.points_delta), 0) into v_balance
    from public.reward_transactions t
    where t.user_id = v_user_id;

    if v_balance < v_reward.points_cost then
        raise exception 'insufficient_points' using errcode = 'P0001';
    end if;

    -- Both writes are in this function's single transaction: any failure rolls both back.
    if v_reward.stock_qty is not null then
        update public.reward_catalog c
        set stock_qty = c.stock_qty - 1
        where c.id = v_reward.id
        returning c.stock_qty into v_stock;
    end if;

    insert into public.reward_transactions (user_id, reward_id, tx_type, points_delta, description, request_id)
    values (
        v_user_id,
        v_reward.id,
        'redeem',
        -v_reward.points_cost,
        'Penukaran reward: ' || v_reward.title,
        p_request_id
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

-- 3. Least-privilege grants: only signed-in users may call it. No table write grants are added.
revoke all on function public.redeem_reward(uuid, uuid) from public, anon, authenticated;
grant execute on function public.redeem_reward(uuid, uuid) to authenticated;
