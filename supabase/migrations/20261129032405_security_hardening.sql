REVOKE ALL ON FUNCTION public.handle_new_user() FROM PUBLIC, anon, authenticated;
REVOKE ALL ON FUNCTION public.enforce_order_status_transition() FROM PUBLIC, anon, authenticated;
REVOKE ALL ON FUNCTION public.add_room_host_as_member() FROM PUBLIC, anon, authenticated;

REVOKE ALL ON FUNCTION public.is_staff() FROM PUBLIC, anon;
GRANT EXECUTE ON FUNCTION public.is_staff() TO authenticated;

REVOKE ALL ON FUNCTION public.is_room_member(uuid) FROM PUBLIC, anon;
GRANT EXECUTE ON FUNCTION public.is_room_member(uuid) TO authenticated;

ALTER FUNCTION public.handle_new_user() SET search_path = pg_catalog, public, auth, pg_temp;
ALTER FUNCTION public.enforce_order_status_transition() SET search_path = pg_catalog, public, auth, pg_temp;
ALTER FUNCTION public.add_room_host_as_member() SET search_path = pg_catalog, public, auth, pg_temp;
ALTER FUNCTION public.is_staff() SET search_path = pg_catalog, public, auth, pg_temp;
ALTER FUNCTION public.is_room_member(uuid) SET search_path = pg_catalog, public, auth, pg_temp;
ALTER FUNCTION public.join_room_by_code(text) SET search_path = pg_catalog, public, auth, pg_temp;
ALTER FUNCTION public.enforce_order_item_pricing_and_options() SET search_path = pg_catalog, public, auth, pg_temp;
ALTER FUNCTION public.recalculate_order_totals(uuid) SET search_path = pg_catalog, public, auth, pg_temp;
ALTER FUNCTION public.sync_order_totals_from_items() SET search_path = pg_catalog, public, auth, pg_temp;
ALTER FUNCTION public.sync_order_total_on_discount_change() SET search_path = pg_catalog, public, auth, pg_temp;

ALTER FUNCTION public.set_updated_at() SET search_path = pg_catalog;

