-- Migration: Historical local representation of initial Sweet Rewards catalog rows already seeded in Production (2026-11-29T16:19:13Z)
-- STATUS: ALREADY APPLIED IN PRODUCTION. Recorded locally for migration history alignment and fresh environment reconstruction.
-- Non-destructive and idempotent. Does NOT enable redemption UI or alter function execution privileges.

insert into public.reward_catalog (title, description, points_cost, is_available, stock_qty)
select seed.title, seed.description, seed.points_cost, seed.is_available, seed.stock_qty
from (
    values
        (
            'CuppaClub Voucher Rp10.000',
            'Voucher potongan Rp10.000 untuk transaksi CuppaClub. Penukaran sementara belum diaktifkan.',
            100,
            true,
            null::integer
        ),
        (
            'Free Pastry',
            'Hadiah satu pastry pilihan dari menu CuppaClub: Cinnamon Sugar Brioche atau Honey Butter Croissant. Penukaran sementara belum diaktifkan.',
            250,
            true,
            null::integer
        ),
        (
            'Free Signature Drink',
            'Hadiah satu minuman pilihan dari menu CuppaClub: Caramel Oat Latte, Iced Aren Brown Sugar Latte, Belgian Dark Choco, atau Strawberry Cream Matcha. Penukaran sementara belum diaktifkan.',
            350,
            true,
            null::integer
        )
) as seed(title, description, points_cost, is_available, stock_qty)
where not exists (
    select 1
    from public.reward_catalog rc
    where lower(trim(rc.title)) = lower(trim(seed.title))
);
