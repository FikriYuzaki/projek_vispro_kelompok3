# Sweet Rewards Club - Desain Kebijakan & Proposal Katalog (Rasio 1 Poin per Rp5.000)

**Status:** Kebijakan inti disetujui untuk desain & implementasi lokal (`20261129181000_sweet_rewards_earn_redeem_reversal.sql` + `SweetRewardsPolicy.vb`). **Belum diaktifkan di Production:** `RewardsService.RedeemBackendApproved` masih `False` dan tabel `reward_catalog` Production masih kosong menunggu persetujuan final katalog.

---

## 1. Kebijakan Final Tahap Desain

| Parameter | Keputusan | Implementasi Server & Client |
|---|---|---|
| Rasio Earn | **1 poin per Rp5.000** (`floor(total_amount / 5000)`) | `award_points_for_order` & `SweetRewardsPolicy.CalculateEarnPoints` |
| Dasar Nominal | `total_amount` sesudah diskon (`total_amount = greatest(0, subtotal - discount_amount)`) | Constraint `chk_orders_total_matches_subtotal_discount` |
| Pemicu Earn | `payment_status = 'paid_sim'` **DAN** `status = 'Completed'` | Trigger `AFTER UPDATE OF status, payment_status ON public.orders` (berjalan pada urutan update mana pun) |
| Pembulatan & Nilai Minimum | Dibulatkan ke bawah; sisa `< Rp5.000` tidak diakumulasi; `total_amount < Rp5.000` -> `0` poin (tanpa baris ledger) | `if v_points <= 0 then return 0; end if;` |
| Anti-Duplikat Earn | Maksimum 1 baris `'earn'` per `order_id` | Partial unique index `uq_reward_earn_per_order` + `ON CONFLICT DO NOTHING` |
| Ledger Append-Only | `INSERT/UPDATE/DELETE` langsung dicabut dari client | `REVOKE ALL` + trigger `trg_reward_transactions_immutable` |
| Reversal & Saldo Negatif | Saldo negatif hanya boleh terjadi akibat **reversal sah** oleh Admin (`reverse_reward_earn`), tercatat sumber, alasan, aktor, dan timestamp | RPC `reverse_reward_earn` (`is_admin()`), `uq_reward_reversal_per_source_tx`, `uq_reward_reversal_per_order` |
| Pembatasan Redeem | Diblokir jika saldo `< 0` (`negative_balance`) atau saldo `< points_cost` (`insufficient_points`) atau stok `<= 0` (`out_of_stock`) | RPC `redeem_reward` dengan `pg_advisory_xact_lock` per akun + `FOR UPDATE` pada katalog |

### Contoh Perhitungan Earn (`floor(total_amount / 5000)`)

| `total_amount` (Setelah Diskon) | Poin Diperoleh |
|---|---:|
| Rp4.999 | 0 *(tidak ada baris ledger)* |
| Rp5.000 | 1 |
| Rp27.500 | 5 |
| Rp47.500 | 9 |
| Rp100.000 | 20 |

---

## 2. Audit Kelayakan Katalog Reward pada Rasio 1 Poin / Rp5.000

Mengacu pada daftar menu riil di [seed_menu.sql](../../supabase/seed_menu.sql):
- **Voucher Diskon Rp10.000:** nilai riil `Rp10.000`.
- **Pastry Pilihan** (*Cinnamon Sugar Brioche* `Rp24.000`, *Honey Butter Croissant* `Rp26.000`): rata-rata nilai riil `Rp25.000`.
- **Signature Drink Reguler** (*Iced Aren Brown Sugar Latte* `Rp30.000`, *Belgian Dark Choco* `Rp32.000`, *Caramel Oat Latte* `Rp34.000`, *Strawberry Cream Matcha* `Rp36.000`): rata-rata nilai riil `Rp33.000`.

Perhitungan persentase nilai reward menggunakan rumus:

$$\text{Persentase Nilai Reward} = \frac{\text{Nilai Reward (Rp)}}{\text{Belanja Pelanggan Minimum (Poin} \times \text{Rp5.000)}} \times 100\%$$

### Perbandingan Skala 20/50/70 Poin vs Kandidat Dasar 100/250/350 Poin

| Nama Reward | Nilai Reward | Skala A: `20 / 50 / 70` poin | Belanja Min (Skala A) | % Nilai (Skala A) | Skala B *(Kandidat Dasar)*: `100 / 250 / 350` poin | Belanja Min (Skala B) | % Nilai (Skala B) |
|---|---|---:|---:|---:|---:|---:|---:|
| **Voucher Diskon Rp10.000** | `Rp10.000` | `20` poin | `Rp100.000` | **10,00%** | `100` poin | `Rp500.000` | **2,00%** |
| **Pastry Pilihan** *(Rp24.000 - Rp26.000, avg Rp25.000)* | `Rp25.000` *(avg)* | `50` poin | `Rp250.000` | **9,60% - 10,40%** *(avg 10,00%)* | `250` poin | `Rp1.250.000` | **1,92% - 2,08%** *(avg 2,00%)* |
| **Signature Drink Reguler** *(Rp30.000 - Rp36.000, avg Rp33.000)* | `Rp33.000` *(avg)* | `70` poin | `Rp350.000` | **8,57% - 10,29%** *(avg 9,43%)* | `350` poin | `Rp1.750.000` | **1,71% - 2,06%** *(avg 1,89%)* |

### Analisis Keberlanjutan Bisnis & Rekomendasi

1. **Skala `20 / 50 / 70 poin` (~9,4% - 10,0% cashback):** terasa cepat diraih oleh pelanggan (~3 sampai 10 cup sudah bisa redeem), tetapi setara potongan harga permanen ~10% pada seluruh omzet yang berisiko menekan margin operasional kafe jika diterapkan jangka panjang.
2. **Kandidat Dasar `100 / 250 / 350 poin` (~1,89% - 2,00% cashback):** sangat aman dan berkelanjutan dari sisi margin F&B (program loyalty kopi komersial umumnya berada di kisaran `2% - 5%`), meskipun pencapaian reward pertama (`Rp500.000` untuk voucher `Rp10.000`) terasa lambat bagi pelanggan kasual.
3. **Opsi Alternatif Menengah (opsional jika ingin konversi lebih aktif tanpa mengorbankan margin):** `50 / 125 / 175 poin` (belanja `Rp250.000 / Rp625.000 / Rp875.000`), menghasilkan nilai balik sehat **3,77% - 4,00%**.

---

## 3. Proposal Katalog Dasar (Belum Dimasukkan ke Production)

Selama belum ada persetujuan akhir, kandidat dasar yang dicatat adalah:

| Nama Reward | Poin Dibutuhkan | Nilai / Harga Estimasi | Stok Awal Usulan | Ketentuan Penggunaan | Estimasi Belanja Pelanggan (`1 pt / Rp5.000`) |
|---|---:|---|---:|---|---:|
| **Voucher Diskon Rp10.000** | `100` poin *(kandidat dasar)* | Rp10.000 | `50` / periode | Potongan Rp10.000 untuk transaksi minimum Rp30.000 di kasir; maksimal 1 voucher per order; tidak dapat diuangkan. | `Rp500.000` |
| **Pastry Pilihan** | `250` poin *(kandidat dasar)* | Rp24.000 - Rp26.000 | `20` | Berlaku untuk 1 item Pastry tersedia (*Honey Butter Croissant* / *Cinnamon Sugar Brioche*); mengikuti ketersediaan stok harian. | `Rp1.250.000` |
| **Signature Drink Reguler** | `350` poin *(kandidat dasar)* | Rp30.000 - Rp36.000 | `20` | Berlaku untuk 1 minuman reguler non-custom atau custom dasar tanpa tambahan topping/espresso berbayar. | `Rp1.750.000` |

**Catatan:** Belum ada baris `INSERT INTO public.reward_catalog` di Production maupun di file migrasi sampai skala poin final disetujui.
