-- Migration: Separate Admin and Staff authorization on catalog, storage, and role assignment
-- STATUS: READY FOR DEPLOYMENT (pending verified backup before applying to production).
-- Non-destructive and idempotent. Safe to run after 20261129032405_security_hardening.sql.

-- 1. Strict admin helper (only profiles.role = 'admin', never trusts user_metadata)
create or replace function public.is_admin()
returns boolean
language sql
stable
security definer
set search_path = pg_catalog, public, auth, pg_temp
as $$
    select exists (
        select 1
        from public.profiles p
        where p.id = auth.uid()
          and p.role = 'admin'
    );
$$;

revoke all on function public.is_admin() from public, anon;
grant execute on function public.is_admin() to authenticated;

-- 2. Menu items & options: public read, Admin-only write (Staff cannot edit catalog/prices)
drop policy if exists "menu_items_staff_insert" on public.menu_items;
drop policy if exists "menu_items_admin_insert" on public.menu_items;
create policy "menu_items_admin_insert"
on public.menu_items
for insert
to authenticated
with check (public.is_admin());

drop policy if exists "menu_items_staff_update" on public.menu_items;
drop policy if exists "menu_items_admin_update" on public.menu_items;
create policy "menu_items_admin_update"
on public.menu_items
for update
to authenticated
using (public.is_admin())
with check (public.is_admin());

drop policy if exists "menu_items_staff_delete" on public.menu_items;
drop policy if exists "menu_items_admin_delete" on public.menu_items;
create policy "menu_items_admin_delete"
on public.menu_items
for delete
to authenticated
using (public.is_admin());

drop policy if exists "menu_options_staff_write" on public.menu_options;
drop policy if exists "menu_options_admin_write" on public.menu_options;
create policy "menu_options_admin_write"
on public.menu_options
for all
to authenticated
using (public.is_admin())
with check (public.is_admin());

-- 3. Reward catalog: public read, Admin-only write
drop policy if exists "reward_catalog_staff_write" on public.reward_catalog;
drop policy if exists "reward_catalog_admin_write" on public.reward_catalog;
create policy "reward_catalog_admin_write"
on public.reward_catalog
for all
to authenticated
using (public.is_admin())
with check (public.is_admin());

-- 4. Storage menu-photos: public read, Admin-only upload/replace/delete
drop policy if exists "menu_photos_staff_insert" on storage.objects;
drop policy if exists "menu_photos_admin_insert" on storage.objects;
create policy "menu_photos_admin_insert"
on storage.objects
for insert
to authenticated
with check (bucket_id = 'menu-photos' and public.is_admin());

drop policy if exists "menu_photos_staff_update" on storage.objects;
drop policy if exists "menu_photos_admin_update" on storage.objects;
create policy "menu_photos_admin_update"
on storage.objects
for update
to authenticated
using (bucket_id = 'menu-photos' and public.is_admin())
with check (bucket_id = 'menu-photos' and public.is_admin());

drop policy if exists "menu_photos_staff_delete" on storage.objects;
drop policy if exists "menu_photos_admin_delete" on storage.objects;
create policy "menu_photos_admin_delete"
on storage.objects
for delete
to authenticated
using (bucket_id = 'menu-photos' and public.is_admin());

-- 5. Safe Admin RPC to promote/demote customer <-> staff without allowing self-demotion
create or replace function public.set_user_role(p_target_user_id uuid, p_new_role text)
returns table (
    user_id uuid,
    email text,
    role text
)
language plpgsql
security definer
set search_path = pg_catalog, public, auth, pg_temp
as $$
#variable_conflict use_column
declare
    v_actor_id uuid;
    v_normalized_role text;
    v_target_role text;
begin
    v_actor_id := auth.uid();
    if v_actor_id is null or not public.is_admin() then
        raise exception 'Admin privilege required'
            using errcode = '42501';
    end if;

    if p_target_user_id is null then
        raise exception 'Target user ID is required'
            using errcode = 'P0001';
    end if;

    if p_target_user_id = v_actor_id then
        raise exception 'Admin cannot modify own role through this RPC'
            using errcode = 'P0001';
    end if;

    v_normalized_role := lower(trim(coalesce(p_new_role, '')));
    if v_normalized_role not in ('customer', 'staff') then
        raise exception 'Allowed target roles are customer or staff only'
            using errcode = 'P0001';
    end if;

    select p.role
    into v_target_role
    from public.profiles p
    where p.id = p_target_user_id
    for update;

    if not found then
        raise exception 'Target profile not found'
            using errcode = 'P0001';
    end if;

    if v_target_role = 'admin' then
        raise exception 'Cannot modify admin account role through this RPC'
            using errcode = '42501';
    end if;

    return query
    update public.profiles p
    set role = v_normalized_role
    where p.id = p_target_user_id
    returning p.id, p.email, p.role;
end;
$$;

revoke all on function public.set_user_role(uuid, text) from public, anon;
grant execute on function public.set_user_role(uuid, text) to authenticated;

