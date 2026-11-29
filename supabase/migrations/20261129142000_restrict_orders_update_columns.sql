-- Migration: Restrict public.orders table privileges and limit UPDATE to status column only
-- Non-destructive and idempotent. Safe to run after 20261129040000_admin_staff_role_separation.sql.

-- 1. Strip all direct privileges on public.orders from PUBLIC and anon
--    (including TRUNCATE, TRIGGER, and REFERENCES).
revoke all on table public.orders from public, anon;

-- 2. Strip table-level UPDATE, DELETE, TRUNCATE, TRIGGER, REFERENCES, and any column UPDATE grants
--    from authenticated, then re-grant only SELECT, INSERT, and column-level UPDATE (status).
--    Row-level authorization remains enforced by:
--      - orders_owner_room_or_staff_read (SELECT)
--      - orders_authenticated_insert (INSERT)
--      - orders_staff_update (UPDATE status for public.is_staff() -> Staff and Admin)
--    Internal order total/history triggers remain SECURITY DEFINER with locked search_path.
revoke all on table public.orders from authenticated;
grant select, insert on table public.orders to authenticated;
grant update (status) on table public.orders to authenticated;
