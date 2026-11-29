-- Migration: Revoke client EXECUTE privileges on public.redeem_reward(uuid, uuid)
-- STATUS: LOCAL DRAFT / PENDING APPROVAL. Do not apply to Production without project owner sign-off.
-- Non-destructive and idempotent. Safe to run after 20261130010000_private_checkout_item_delete_and_room_management.sql.
--
-- Context:
--   Sweet Rewards redemption is intentionally disabled in the client (RewardsService.RedeemBackendApproved = False).
--   Revoking EXECUTE from PUBLIC, anon, and authenticated aligns fresh chronological replays with Production
--   without modifying prior migrations, reward_catalog rows, or service_role privileges.

revoke all on function public.redeem_reward(uuid, uuid) from public, anon, authenticated;
