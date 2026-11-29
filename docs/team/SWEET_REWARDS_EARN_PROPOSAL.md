# Sweet Rewards Club - Proposal Mekanisme Earn Poin

**Status:** PROPOSAL, menunggu keputusan Fikri. Tidak ada bagian dokumen ini yang sudah ditulis ke migration, ke kode aplikasi, atau ke database.
**Penulis:** Visel

Schema baseline tidak menentukan kapan dan berapa poin diberikan. Dokumen ini mengusulkan aturan, menandai setiap angka yang perlu diputuskan, dan menjelaskan mekanisme server-side agar pelanggan tidak bisa menambah poin sendiri.

## 1. Data yang tersedia di schema

Dari tabel `orders`:

| Kolom | Nilai | Catatan |
|---|---|---|
| `status` | `Waiting`, `Preparing`, `Ready`, `Completed` | Alur pesanan Live Brew Tracker |
| `payment_status` | `pending`, `paid_sim`, `cancelled` | `paid_sim` adalah satu-satunya status "sudah dibayar" |
| `subtotal`, `discount_amount`, `total_amount` | numeric(12,2) | Belum terlihat constraint `total = subtotal - discount` |
| `customer_id` | uuid, boleh null | Order tanpa pelanggan tidak punya akun untuk diberi poin |

Dari `reward_transactions`: `uq_reward_earn_per_order` menjamin satu order hanya punya satu baris `earn` (partial unique index pada `order_id` untuk `tx_type = 'earn'`).

## 2. Kondisi order yang layak mendapat poin (usulan)

Order layak jika **semua** syarat berikut benar:

1. `payment_status = 'paid_sim'`
2. `status = 'Completed'`
3. `customer_id` tidak null
4. `total_amount > 0`

Alasan: poin tidak diberikan untuk order yang belum dibayar atau sudah dibatalkan, dan `Completed` memastikan pesanan benar-benar diserahkan sehingga pembatalan di tengah proses tidak menyisakan poin.

**Keputusan untuk Fikri (A):** poin diberikan saat `paid_sim` saja (lebih cepat terasa bagi pelanggan, tetapi perlu reversal bila dibatalkan sesudahnya), atau saat `paid_sim` + `Completed` (usulan, tanpa reversal untuk kasus pembatalan sebelum selesai).

## 3. Formula konversi (usulan)

```
dasar_poin = total_amount            -- nilai yang benar-benar dibayar, sesudah diskon
poin       = floor(dasar_poin / 1000)  -- 1 poin per Rp 1.000
```

Aturan pembulatan: dibulatkan ke bawah. Sisa di bawah Rp 1.000 tidak dibawa ke order berikutnya.
Jika `poin = 0`, tidak ada baris ledger yang dibuat (kolom `points_delta` tidak boleh nol).

| total_amount | poin |
|---|---|
| Rp 999 | 0 (tidak ada baris) |
| Rp 25.000 | 25 |
| Rp 47.500 | 47 |
| Rp 120.000 | 120 |

**Keputusan untuk Fikri (B):** rasio 1 poin per Rp 1.000 hanyalah titik awal. Rasio lain (misalnya Rp 10.000) mengubah harga reward di katalog secara tidak langsung, jadi perlu dicocokkan dengan `points_cost` yang akan dipakai staf.
**Keputusan untuk Fikri (C):** pastikan `total_amount` memang sudah dikurangi diskon. Jika tidak, dasar poin harus `subtotal - discount_amount`.

## 4. Diskon, pembatalan, refund

- **Diskon:** poin dihitung dari nilai setelah diskon (bagian 3). Diskon tidak menghasilkan poin.
- **Dibatalkan sebelum earn:** `payment_status = 'cancelled'` tidak pernah layak, tidak ada baris.
- **Dibatalkan atau refund sesudah earn:** ledger bersifat append-only, jadi baris `earn` lama tidak diedit. Dibuat baris `adjust` dengan `points_delta` negatif sebesar earn semula, `order_id` sama, deskripsi menyebut alasannya. Perlu index unik tambahan agar reversal tidak ganda:
  `create unique index uq_reward_reversal_per_order on reward_transactions (order_id) where tx_type = 'adjust' and order_id is not null;`
- **Refund sebagian:** di luar cakupan usulan ini. Schema belum punya data refund.

**Keputusan untuk Fikri (D):** jika poin hasil order sudah dipakai untuk redeem, reversal bisa membuat saldo negatif. Pilihan: izinkan saldo negatif sampai terisi kembali, atau batasi reversal sebesar saldo (sisa dicatat untuk review staf). UI Sweet Rewards sudah menampilkan angka negatif apa adanya.

## 5. Pencegahan poin ganda

1. `uq_reward_earn_per_order` sudah ada; penulisan memakai `insert ... on conflict (order_id) where tx_type = 'earn' and order_id is not null do nothing`, sehingga pemanggilan ulang menjadi tidak berefek.
2. Pemberian dilakukan oleh trigger/fungsi di database, bukan oleh aplikasi desktop, sehingga tidak bergantung pada klien yang menekan tombol dua kali.
3. Reversal dijaga `uq_reward_reversal_per_order` (bagian 4).

## 6. Mekanisme server-side (usulan)

Rekomendasi: trigger `after update of status, payment_status on public.orders` yang memanggil fungsi internal `award_points_for_order(order_id)`.

- Fungsi `security definer`, `set search_path = public, pg_temp`.
- `revoke all ... from public, anon, authenticated`: tidak ada role klien yang dapat memanggilnya, jadi pelanggan tidak dapat menambah poin sendiri. Hanya trigger (dan owner) yang menjalankannya.
- Fungsi membaca order dari tabel (bukan dari parameter klien), memeriksa kondisi bagian 2, menghitung poin bagian 3, lalu menulis satu baris `earn` dengan `user_id = orders.customer_id`.
- Alternatif jika Fikri tidak ingin trigger pada `orders` (tabel milik fitur Live Brew Tracker): fungsi `award_points_for_order(p_order_id uuid)` yang hanya bisa dipanggil `is_staff()`, dipanggil dari alur kasir.

Sketsa (BELUM diuji dan BELUM menjadi migration):

```sql
create or replace function public.award_points_for_order(p_order_id uuid)
returns void language plpgsql security definer set search_path = public, pg_temp as $$
declare v_order public.orders%rowtype; v_points integer;
begin
    select * into v_order from public.orders where id = p_order_id;
    if not found or v_order.customer_id is null
       or v_order.payment_status <> 'paid_sim' or v_order.status <> 'Completed' then
        return;
    end if;
    v_points := floor(v_order.total_amount / 1000)::integer;
    if v_points <= 0 then return; end if;
    insert into public.reward_transactions (user_id, order_id, tx_type, points_delta, description)
    values (v_order.customer_id, v_order.id, 'earn', v_points, 'Poin dari order ' || v_order.order_number)
    on conflict (order_id) where tx_type = 'earn' and order_id is not null do nothing;
end $$;
```

## 7. Tes yang akan dibuat setelah disetujui

- Order `paid_sim` + `Completed` memberi poin sesuai tabel bagian 3.
- Order `pending`, `cancelled`, atau belum `Completed` tidak memberi poin.
- Order tanpa `customer_id` tidak memberi poin.
- Update order berulang atau dua update bersamaan hanya menghasilkan satu baris earn.
- Pembatalan sesudah earn menghasilkan satu reversal.
- Pelanggan tidak dapat memanggil fungsi earn (permission denied) dan tidak dapat insert ke ledger.
- Bulatan: Rp 999 tidak menghasilkan baris, Rp 47.500 menghasilkan 47.

## 8. Daftar keputusan yang dibutuhkan

| Kode | Pertanyaan | Usulan |
|---|---|---|
| A | Kapan poin diberikan | `paid_sim` + `Completed` |
| B | Rasio poin | 1 poin per Rp 1.000 |
| C | Dasar nilai | `total_amount` (setelah diskon), setelah memastikan constraint |
| D | Reversal yang membuat saldo negatif | Perlu keputusan |
| E | Trigger pada `orders` atau fungsi khusus staf | Trigger |
