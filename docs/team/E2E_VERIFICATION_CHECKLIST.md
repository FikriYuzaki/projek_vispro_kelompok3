# Prosedur & Checklist Final Manual End-to-End Testing CuppaClub (Dua Fase)

Dokumen ini menjadi panduan eksekusi dan lembar pencatatan resmi **Manual End-to-End Testing** aplikasi desktop [CuppaClub.exe](file:///C:/projek_vispro_kel3_CuppaClub/Release/CuppaClub-win-x64/CuppaClub.exe) pada proyek Supabase produksi `mxvgmqninjinwqnvpdhq` menggunakan tiga akun terpisah oleh satu penguji.

---

## 1. Temuan Production Safety Preflight

Berdasarkan audit kode aplikasi ([MenuService.vb](file:///C:/projek_vispro_kel3_CuppaClub/CuppaClub/CuppaClub/Services/MenuService.vb), [FriendsOrderService.vb](file:///C:/projek_vispro_kel3_CuppaClub/CuppaClub/CuppaClub/Services/FriendsOrderService.vb), [BrewTrackerService.vb](file:///C:/projek_vispro_kel3_CuppaClub/CuppaClub/CuppaClub/Services/BrewTrackerService.vb)) dan skema SQL ([schema.sql](file:///C:/projek_vispro_kel3_CuppaClub/CuppaClub/supabase/schema.sql)):

1. **Aplikasi desktop belum menyediakan fitur hapus/batal:** Tidak ada aksi hapus atau batal pada `orders`, `order_rooms`, `menu_items`, maupun foto pada bucket `menu-photos`. Role `authenticated` juga tidak memiliki privilege `DELETE` pada `public.orders`.
2. **Dampak update status `orders` aman:** Trigger pada `public.orders` hanya menjalankan `trg_orders_updated_at` (`updated_at`), `trg_orders_status_transition` (mencatat `order_status_history`), dan `trg_orders_sync_total_on_discount`. Transisi status tidak memicu pembayaran sungguhan (`payment_method = 'cashier_sim'`, `payment_status = 'pending'`) maupun pemberian poin `reward_transactions`.
3. **Proteksi hapus Storage SQL:** Trigger `storage.protect_delete()` memblokir `DELETE` SQL langsung pada `storage.objects`; penghapusan file foto uji harus dilakukan melalui **Supabase Dashboard -> Storage -> `menu-photos`** atau **Storage API** dengan sesi Admin.
4. **Skenario wajib ditandai `NOT TESTED` di Produksi:**
   - **Pembayaran sungguhan (`NOT TESTED`):** Tidak diimplementasikan dan tidak boleh diuji dengan transaksi nyata.
   - **Penukaran reward / `redeem_reward` (`NOT TESTED`):** Sengaja dinonaktifkan (`RewardsService.RedeemBackendApproved = False`).
   - **Modifikasi 8 item katalog produksi asli (`NOT TESTED`):** Jangan mengubah nama, harga, foto, atau ketersediaan item asli.
   - **Modifikasi pesanan pelanggan asli (`NOT TESTED`):** Jangan mengubah status pesanan milik pengguna nyata.

### Kriteria Pencatatan Status
Catat perilaku **aktual** yang diamati (bukan sekadar tombol tampil atau hilang):
- `PASS`: dijalankan langsung dan perilaku aktual sesuai ekspektasi.
- `PARTIAL`: skenario dibuka/dijalankan, namun cakupan pembuktian belum penuh karena kondisi data uji kosong (mis. belum ada pesanan atau katalog reward kosong).
- `FAIL`: ditemukan kesalahan, error, atau kebocoran hak akses.
- `BLOCKED`: tidak dapat dijalankan karena keterbatasan akses/kredensial/prasyarat.
- `NOT TESTED`: sengaja tidak dijalankan karena berisiko terhadap data atau proses Production.

---

## 2. Akun Uji & Persiapan

1. **Customer Uji:** 1 akun Customer khusus pengujian (mis. akun uji terlabel, **bukan** akun pelanggan asli).
2. **Staff:** 1 akun Staff produksi yang sudah tersedia (`Fikristaff`), **dengan persetujuan pemilik akun**.
3. **Admin:** `ajafikri999@gmail.com` (`FikriYuzaki`, `role = admin`).

Aturan keamanan: jangan mereset password akun produksi, jangan menyimpan password/token ke repository atau chat, dan jalankan `C:\projek_vispro_kel3_CuppaClub\Release\CuppaClub-win-x64\CuppaClub.exe`.

---

## 3. FASE 1 - Non-Destructive Manual Testing (Selesai - 29 November 2026)

**Aturan ketat Fase 1:** Dijalankan berurutan **Customer -> Staff -> Admin** tanpa `INSERT`, `UPDATE`, atau `DELETE` terhadap data bisnis produksi.

### 1A. Customer Uji (Non-Destructive)

| ID | Skenario & Langkah Uji Aktual | Hasil Diharapkan | Status | Hasil Aktual | Catatan |
|---|---|---|---|---|---|
| CST-01 | Login dengan akun Customer khusus pengujian. | Login sukses; tombol pengaturan Supabase di sidebar tidak tampil. | `PASS` | Login berhasil dan masuk ke halaman utama Customer. | Tidak ada kontrol Admin/Staff yang tampil. |
| CST-02 | Buka `Café Menu Gallery`: cari `"Caramel"`, filter kategori `Coffee`, toggle tampilkan menu habis, klik beberapa kartu item. | Katalog 8 item termuat, pencarian & filter akurat, panel detail tampil; tombol tambah/edit/hapus menu tidak tampil. | `PASS` | Katalog tampil, pencarian, filter, dan detail menu berjalan sesuai fungsi. | Foto menu belum tersedia (`UX-04`, menampilkan placeholder). |
| CST-03 | Buka `My Drink Creator`: pilih `Caramel Oat Latte`, atur opsi kustomisasi & jumlah, lalu siapkan draft lokal. | Kalkulasi harga akurat dan draft tersimpan lokal tanpa menulis ke database. | `PASS` | Kustomisasi minuman & perhitungan harga berjalan; draft `2x Caramel Oat Latte` dibuat dengan subtotal `Rp136.000`. | Temuan UX: JSON teknis terlihat di modal draft (`UX-01`) dan teks tombol `Bersihkan` terpotong (`UX-02`). |
| CST-05 | Buka `Live Brew Tracker` sebagai Customer. | Hanya menampilkan daftar pesanan milik Customer uji tersebut tanpa pesanan pelanggan lain dan tanpa kontrol ubah status. | `PARTIAL` | Halaman `Live Brew Tracker` berhasil dibuka, namun akun Customer uji belum memiliki pesanan. | Isolasi lintas Customer dan ketiadaan kontrol ubah status belum dapat dibuktikan melalui uji GUI ini (tergantung Fase 2 / sudah diuji via SQL rollback sebelumnya). |
| CST-06 | Buka `Sweet Rewards Club`. | Katalog & riwayat poin tampil tanpa error; tombol `Tukar reward` nonaktif (`NOT TESTED` untuk redeem). | `PARTIAL` | Halaman berhasil dibuka, saldo `0 poin`, katalog reward kosong (`UX-05`). | Tombol yang terlihat berlabel `Muat`, bukan `Tukar Reward` (`UX-03`). Penukaran belum dapat diuji. |
| CST-07 | Klik Keluar / Logout dari akun Customer. | Session bersih, tampilan kembali ke mode belum login. | `PASS` | Logout Customer berhasil. | Session bersih sebelum beralih ke Staff. |

### 1B. Staff (Non-Destructive, dengan Persetujuan Pemilik Akun)

| ID | Skenario & Langkah Uji Aktual | Hasil Diharapkan | Status | Hasil Aktual | Catatan |
|---|---|---|---|---|---|
| STF-01 | Login memakai akun Staff yang sudah disetujui pemiliknya. | Login berhasil; tombol pengaturan Supabase di sidebar tidak tampil. | `PASS` | Login berhasil; identitas `Fikristaff` dan role `Staf` tampil. | Kontrol pengaturan Supabase khusus Admin tidak tampil. |
| STF-02 | Buka `Café Menu Gallery` lalu pilih item menu. | Tombol `+ Tambah Menu`, `Edit`, toggle ketersediaan, dan upload foto **tidak tampil** bagi Staff. | `PASS` | Tombol `Tambah Menu`, `Edit`, kontrol harga/ketersediaan, dan upload foto tidak tersedia. | Konsisten dengan policy Admin-only di database. |
| STF-03 | Buka `Sweet Rewards Club`. | Tidak ada tombol tambah, edit, atau hapus katalog reward. | `PASS` | `Sweet Rewards Club` berhasil dibuka tanpa kontrol pengelolaan atau penukaran reward. | Katalog masih kosong (`UX-05`). |
| STF-05 | Buka `Live Brew Tracker` (hanya inspeksi, tanpa mengubah pesanan yang ada). | Antrean pesanan terbaca; panel detail **tidak** menyediakan input untuk mengubah `customer_id`, `discount_amount`, `subtotal`, atau `total_amount`. | `PASS` | Tidak tersedia kontrol untuk mengubah subtotal, diskon, total transaksi, maupun kepemilikan pesanan; kontrol perubahan status tetap tersedia. | Selaras dengan pembatasan kolom `orders.status` (`20261129142000`). |
| STF-06 | Klik Keluar / Logout dari akun Staff. | Session Staff bersih sebelum beralih ke Admin. | `PASS` | Logout Staff berhasil. | Session Staff bersih sepenuhnya. |

### 1C. Admin (Non-Destructive, `ajafikri999@gmail.com`)

| ID | Skenario & Langkah Uji Aktual | Hasil Diharapkan | Status | Hasil Aktual | Catatan |
|---|---|---|---|---|---|
| ADM-01 | Login memakai `ajafikri999@gmail.com`. | Login berhasil; kontrol pengaturan Supabase di sidebar tersedia bagi Admin. | `PASS` | Login `ajafikri999@gmail.com` berhasil; identitas `FikriYuzaki`, role `Admin`, dan status Supabase `Terhubung` tampil. | Akses Admin terdeteksi normal. |
| ADM-02 | Buka `Café Menu Gallery`, inspeksi tombol aksi Admin tanpa menyimpan perubahan. | Tombol `+ Tambah Menu`, `Edit Menu`, dan `Tandai Habis` tampil aktif. | `PASS` | Kontrol `+ Tambah Menu`, `Edit Menu`, dan `Tandai Habis` terlihat sesuai role Admin. | Fungsi perubahan tidak dijalankan pada Fase 1. |
| ADM-06 | Periksa harga, foto, dan ketersediaan 8 item menu produksi asli (`Tampilkan habis` dicentang). | Seluruh 8 item asli utuh dan terbaca benar. | `PASS` | Setelah checkbox `Tampilkan habis` dicentang, terlihat `8` dari `8` menu (`7` tersedia dan `1` habis: `Classic Tiramisu Cup`). | Data katalog produksi tidak diubah. |
| ADM-07 | Buka `Live Brew Tracker` (hanya inspeksi antrean, tanpa mengubah pesanan asli). | Daftar antrean & detail pesanan terbaca lengkap bagi Admin. | `PASS` | `Live Brew Tracker` menampilkan antrean, detail pesanan, item, nominal, metode/status pembayaran, dan riwayat status. | Tidak ada perubahan status dilakukan. |
| ADM-08 | Klik Keluar / Logout dari akun Admin. | Session Admin bersih sepenuhnya. | `PASS` | Logout Admin berhasil. | Sesi Admin ditutup bersih. |

---

## 4. Temuan UX Fase 1 & Status Retest

| ID | Lokasi / Fitur | Deskripsi Temuan | Rekomendasi / Tindakan Perbaikan | Status |
|---|---|---|---|---|
| UX-01 | `My Drink Creator` - Modal Draft Pesanan (`DrinkDraftPreviewDialog`) | Modal Draft Pesanan sebelumnya menampilkan JSON teknis kepada Customer (`2x Caramel Oat Latte` subtotal `Rp136.000`). | Diganti menjadi ringkasan pesanan berbahasa Indonesia (`Minuman`, `Kategori`, `Ukuran`, `Tingkat Gula`, `Tingkat Es`, `Jenis Susu`, `Topping`, opsi lain, `Jumlah`, rincian harga, `Catatan`) melalui `FormatDraftSummary`, tombol `Salin JSON` dihapus, dan JSON tetap dipertahankan di internal `ConfiguredDrinkDraft` / `DrinkDraftHandoff`. | **`FIXED & VERIFIED`** (`PASS` retest) |
| UX-02 | `My Drink Creator` - Modal Draft Pesanan | Teks tombol `Bersihkan` (`Bersihkan Semua`) sebelumnya terpotong. | Dialog diperlebar (`680 x 486`) dengan `LayoutFooterButtons()` yang mengukur lebar teks dinamis, padding `12px`, `MinimumSize`, serta posisi non-tumpuk untuk `Hapus Terpilih`, `Bersihkan Semua`, dan `Tutup`; fungsi hapus terpilih (`2 -> 1`) dan bersihkan (`1 -> 0`) lulus retest. | **`FIXED & VERIFIED`** (`PASS` retest) |
| UX-03 | `Sweet Rewards Club` (`SweetRewardsControl`) | Label tombol `Muat` sebelumnya kurang jelas karena teks `Muat ulang` terpotong pada ukuran `100px`. | Diseragamkan menjadi **`Muat Ulang`** dengan lebar dinamis (`MinimumSize` `128 x 36`, padding `10px`), non-tumpuk dengan label saldo, dan diuji klik ulang tanpa error; logika saldo & `RedeemBackendApproved = False` tidak diubah. | **`FIXED & VERIFIED`** (`PASS` retest) |
| UX-04 | `Café Menu Gallery` & `My Drink Creator` | Foto menu belum tersedia sehingga seluruh kartu katalog menampilkan placeholder. | Di luar scope perbaikan UX; Admin (`ajafikri999@gmail.com`) mengunggah foto resmi 8 item menu ke bucket `menu-photos` bila siap dirilis penuh. | `OPEN` (Di luar scope) |
| UX-05 | `Sweet Rewards Club` (`reward_catalog`) | Katalog reward di database produksi masih kosong sehingga daftar reward dan skenario penukaran belum dapat diuji secara penuh. | Di luar scope perbaikan UX; Admin mengisi item `reward_catalog` bila fitur reward siap ditampilkan (tombol redeem tetap nonaktif selama backend redeem belum disetujui). | `OPEN` (Di luar scope) |

---

## 5. FASE 2 - Controlled Testing (DITUNDA - `NOT TESTED` di Fase 1)

> **PERINGATAN:** Seluruh skenario di bawah ini menulis data permanen ke database atau Storage produksi (`[PERMANEN - BUTUH CLEANUP MANUAL]`). Pada Fase 1, kelima skenario ini **sengaja tidak dijalankan** dan tetap berstatus `NOT TESTED`.

| ID | Role & Skenario `[PERMANEN - BUTUH CLEANUP MANUAL]` | Data Permanen yang Dibuat | Status | Hasil Aktual | Catatan |
|---|---|---|---|---|---|
| ADM-03 | `[PERMANEN]` Admin menambah item uji baru `[UJI] Caramel Test` (`Coffee`, harga `25000`, `is_available = false`). **Jangan pernah memesan item ini.** | `1` baris `public.menu_items` | `NOT TESTED` | Tidak menambahkan menu baru. | Ditunda pada Fase 1 agar tidak meninggalkan data permanen di Production. |
| ADM-04 | `[PERMANEN]` Admin mengubah harga item `[UJI]` (`25000` -> `27500`) dan toggle ketersediaan. | Update baris `public.menu_items` `[UJI]` | `NOT TESTED` | Tidak mengubah menu produksi. | Ditunda pada Fase 1 sesuai aturan non-destructive. |
| ADM-05 | `[PERMANEN]` Admin mengunggah 1 foto PNG/JPG uji pada `[UJI] Caramel Test`. | `1` objek di `storage.objects` (`menu-photos`) + `image_url` | `NOT TESTED` | Tidak mengunggah foto ke Production. | Ditunda pada Fase 1 agar tidak meninggalkan objek permanen di Storage. |
| CST-04 | `[PERMANEN]` Customer uji membuat 1 room `[UJI] E2E Room`, menambah item, melihat total server, lalu mengunci room. | `1` `order_rooms`, `1` `room_members`, `1` `orders`, `1` `order_items`, `1` `order_status_history` | `NOT TESTED` | Pembuatan Friends Order Room ditunda karena menghasilkan data permanen di Production. | Membutuhkan cleanup manual SQL bila kelak dijalankan. |
| STF-04 | `[PERMANEN]` Staff memajukan status **pesanan uji dari `CST-04`** berurutan `Waiting` -> `Preparing` -> `Ready` -> `Completed`. | `3` baris tambahan `order_status_history` + update `orders.status` | `NOT TESTED` | Perubahan status pesanan sengaja tidak dilakukan karena akan menulis data permanen. | Menunggu ketersediaan pesanan uji terkontrol. |

### Pengujian Non-Fungsional / Risiko Tinggi (Tetap `NOT TESTED` di Produksi)

| ID | Skenario yang Dikecualikan | Alasan | Status Wajib | Catatan |
|---|---|---|---|---|
| EXC-01 | Pembayaran sungguhan (`paid_sim` / gateway nyata) | Risiko transaksi palsu di produksi; aplikasi memakai simulasi `pending`. | `NOT TESTED` | Tidak dijalankan di Production. |
| EXC-02 | Penukaran poin reward (`redeem_reward`) | Fitur backend penukaran belum disetujui (`RedeemBackendApproved = False`) dan katalog kosong. | `NOT TESTED` | Tidak dijalankan di Production. |
| EXC-03 | Mengubah/menghapus 8 item katalog asli atau pesanan pelanggan asli | Berisiko merusak data produksi pengguna lain. | `NOT TESTED` | Tidak dijalankan di Production. |

---

## 6. Hubungan Foreign Key & Prosedur Cleanup Spesifik (Jika Fase 2 Dijalankan)

### Peta Relasi Foreign Key Terkait
- `public.order_items.menu_item_id` -> `public.menu_items(id)` (**`ON DELETE RESTRICT`**): baris `menu_items` **tidak dapat** dihapus selama masih ada `order_items` yang merujuk ke ID menu tersebut.
- `public.order_items.order_id` -> `public.orders(id)` (**`ON DELETE CASCADE`**): menghapus baris `orders` otomatis menghapus `order_items` miliknya.
- `public.order_status_history.order_id` -> `public.orders(id)` (**`ON DELETE CASCADE`**): menghapus baris `orders` otomatis menghapus riwayat status miliknya.
- `public.room_members.room_id` -> `public.order_rooms(id)` (**`ON DELETE CASCADE`**): menghapus baris `order_rooms` otomatis menghapus daftar anggota room tersebut.
- `public.orders.room_id` -> `public.order_rooms(id)` (**`ON DELETE SET NULL`**): menghapus `order_rooms` tidak menghapus `orders`, melainkan hanya mengosongkan `room_id`. Oleh karena itu, **`orders` uji wajib dihapus lebih dulu sebelum `order_rooms` dan `menu_items` `[UJI]`**.

### Urutan Cleanup Wajib di Supabase Dashboard / SQL Editor Pemilik Proyek
Jalankan berurutan dari langkah 1 ke langkah 4 setelah selesai mencatat hasil Fase 2:

1. **Hapus Pesanan Uji terlebih dahulu (`orders` -> cascade ke `order_items` & `order_status_history`):**
   ```sql
   select id, order_number, room_id, customer_id, status
   from public.orders
   where order_number = '<ORDER_NUMBER_UJI>';

   -- Pastikan hanya 1 baris uji yang cocok sebelum DELETE:
   delete from public.orders
   where order_number = '<ORDER_NUMBER_UJI>';
   ```
2. **Hapus Friends Order Room Uji (`order_rooms` -> cascade ke `room_members`):**
   ```sql
   select id, room_code, title, host_user_id
   from public.order_rooms
   where room_code = '<ROOM_CODE_UJI>' and title like '[UJI]%';

   delete from public.order_rooms
   where room_code = '<ROOM_CODE_UJI>' and title like '[UJI]%';
   ```
3. **Catat path foto lalu hapus Menu Uji `[UJI]` (`menu_items`):**
   ```sql
   select id, name, image_url
   from public.menu_items
   where name like '[UJI]%';

   delete from public.menu_items
   where name like '[UJI]%';
   ```
4. **Hapus Foto Uji di Bucket `menu-photos`:**
   - Buka **Supabase Dashboard -> Storage -> `menu-photos`**, cari path `menu/<guid>.png` dari kolom `image_url` langkah 3, lalu hapus lewat UI Storage (atau Storage API Admin; **jangan** memakai `DELETE FROM storage.objects` di SQL Editor karena diblokir trigger `storage.protect_delete()`).
5. **Verifikasi Cleanup:**
   Pastikan `public.menu_items` kembali berjumlah `8` item produksi asli, `menu-photos` bersih dari objek uji, serta tidak ada `order_rooms` / `orders` bertanda `[UJI]` yang tersisa.

---

## 7. Opsional: Uji HTTP Storage API Terisolasi (Jika Diperlukan Bukti API)

Jika ingin menguji `POST`, `PUT` (replace), dan `DELETE` Storage API serta `PATCH orders.discount_amount` secara otomatis dengan cleanup langsung di blok `finally` menggunakan objek sementara `verify-test/role-matrix-<guid>.png`:
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\supabase\tests\verify_role_matrix.ps1 -Interactive
```

---

## 8. Ringkasan Hasil Pengujian Fase 1 & Retest UX

- **Tanggal & Waktu Pengujian:** `29 November 2026`
- **Build yang Diuji:** Fase 1 pada `CuppaClub-win-x64` (`origin/main` `15a62c8`); Retest UX-01..03 pada build `Release` terbaru pasca-perbaikan (`0` penulisan data bisnis ke Production)
- **Hasil Fase 1 (Non-Destructive, `16` skenario):** **`14 PASS` | `2 PARTIAL` (`CST-05`, `CST-06`) | `0 FAIL` | `0 BLOCKED` | `0 NOT TESTED`**
- **Hasil Retest Perbaikan UX (`UX-01`, `UX-02`, `UX-03`):** **`3/3 PASS (FIXED & VERIFIED)`** (`19/19` pemeriksaan non-destruktif pada harness `My Drink Creator` & `Sweet Rewards Club` lulus)
- **Hasil Fase 2 (Controlled, `5` skenario):** **`5 NOT TESTED`** (`CST-04`, `STF-04`, `ADM-03`, `ADM-04`, `ADM-05`) + **`3 NOT TESTED`** pengecualian wajib (`EXC-01`–`EXC-03`)
- **Status Temuan UX (`5` poin):**
  1. `UX-01`: **`FIXED & VERIFIED`** (`PASS` retest: ringkasan draft ramah pengguna tanpa JSON teknis; JSON internal tetap utuh).
  2. `UX-02`: **`FIXED & VERIFIED`** (`PASS` retest: tombol `Hapus Terpilih`, `Bersihkan Semua`, `Tutup` tidak terpotong & tidak bertumpuk).
  3. `UX-03`: **`FIXED & VERIFIED`** (`PASS` retest: tombol `Muat Ulang` jelas, tidak terpotong, tidak bertumpuk).
  4. `UX-04`: `OPEN` (foto menu belum tersedia, di luar scope perbaikan kode).
  5. `UX-05`: `OPEN` (katalog reward masih kosong, di luar scope perbaikan kode).
