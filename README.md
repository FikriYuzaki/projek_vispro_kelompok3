# CuppaClub - Desktop Cafe App

CuppaClub adalah aplikasi desktop kafe berbasis **VB.NET Windows Forms** (`.NET 10.0-windows`, `PerMonitorV2`) yang terintegrasi dengan **Supabase** (`Supabase` NuGet `8.12.0` untuk Auth, PostgREST, Realtime, dan Storage).

---

## 1. Lima Fitur Utama

Seluruh lima modul berikut terdaftar dengan status `FeatureStatus.Available` pada `CuppaClub/Core/FeatureRegistry.vb`:

1. **Café Menu Gallery (`MenuGalleryControl`):**
   - Katalog kopi, non-kopi, pastry, dan dessert dari Supabase (`public.menu_items`).
   - Pencarian kata kunci, filter kategori, toggle tampilkan item habis, dan panel detail produk.
   - Pengelolaan menu (tambah, edit, ketersediaan, upload foto ke bucket `menu-photos`) dibatasi hanya untuk role **Admin**.
2. **My Drink Creator (`DrinkCreatorControl`):**
   - Kustomisasi minuman tersedia berdasarkan `public.menu_options` (ukuran, tingkat gula, tingkat es, jenis susu, topping, extra espresso, jumlah, dan catatan).
   - Kalkulasi harga real-time dan pratinjau modal Draft Pesanan berbahasa Indonesia (`DrinkDraftPreviewDialog`) dengan payload JSON internal di `DrinkDraftHandoff` per sesi akun.
3. **Friends Order Room (`FriendsOrderControl`):**
   - Pembuatan room pemesanan grup, bergabung lewat kode 8 karakter melalui RPC server-side `join_room_by_code`, validasi harga & opsi di server, penguncian room oleh host (`LockRoomAsync`), serta sinkronisasi Realtime (`supabase_realtime`).
4. **Live Brew Tracker (`BrewTrackerControl`):**
   - Pelacakan antrean & status pesanan (`Waiting` -> `Preparing` -> `Ready` -> `Completed`) beserta riwayat transisi (`public.order_status_history`).
   - Customer hanya melihat pesanan miliknya atau room yang diikuti tanpa kontrol ubah status; Staff dan Admin dapat memajukan status secara berurutan.
5. **Sweet Rewards Club (`SweetRewardsControl`):**
   - Menampilkan saldo poin yang dihitung dari ledger `public.reward_transactions`, daftar `public.reward_catalog`, serta riwayat transaksi poin.
   - *Status saat ini:* penukaran reward dari aplikasi sengaja dinonaktifkan (`RewardsService.RedeemBackendApproved = False`) karena RPC penukaran menunggu review/aktivasi terpisah, dan katalog reward produksi saat ini masih kosong (`0` item).

---

## 2. Pembagian Role & Keamanan Database

Hak akses ditegakkan di **PostgreSQL Row Level Security (RLS)**, privilege tabel/kolom, dan fungsi `SECURITY DEFINER`:

- **`customer`:** Role default untuk seluruh pendaftaran baru (`handle_new_user()` mengabaikan `user_metadata`). Hanya membaca/menulis data miliknya atau room yang diikuti; tidak dapat mengubah `profiles.role` maupun `orders.status`.
- **`staff`:** `is_staff()` mengembalikan `true` untuk `staff` dan `admin`. Staff dapat membaca antrean `orders` dan memperbarui kolom `orders.status` secara berurutan. Staff **tidak dapat** mengubah katalog menu, opsi menu, katalog reward, foto `menu-photos`, role pengguna, maupun kolom sensitif `orders` (`customer_id`, `discount_amount`, `subtotal`, `total_amount`, `order_number`, `payment_status`).
- **`admin`:** `is_admin()` hanya bernilai `true` untuk `profiles.role = 'admin'`. Admin mengelola katalog `menu_items`, `menu_options`, `reward_catalog`, foto bucket `menu-photos`, pengaturan koneksi Supabase di aplikasi, serta promosi/demosi `customer <-> staff` melalui RPC `set_user_role` (tidak dapat menurunkan diri sendiri atau mengubah akun `admin` lain).
- **Keterbatasan UI saat ini:** Penghapusan baris `menu_items`, pengelolaan `reward_catalog`, serta pembatalan/penghapusan `orders` dan `order_rooms` belum memiliki tombol khusus di aplikasi desktop dan dikelola via kebijakan database/Dashboard pemilik proyek.

Panduan bootstrap Admin pertama dan checklist verifikasi keamanan tersedia di [ADMIN_BOOTSTRAP.md](docs/team/ADMIN_BOOTSTRAP.md).

---

## 3. Struktur Repository & Urutan Skema Database

```text
CuppaClub.slnx
CuppaClub/
  Core/                 # AppConfig, AppSession, AppTheme, FeatureRegistry
  Features/             # 5 UserControl fitur utama + ComingSoonControl
  Forms/                # FrmMain, LoginForm, MenuItemEditorForm, SupabaseConfigForm
  Models/               # Model PostgREST & DTO handoff
  Services/             # AuthService, MenuService, DrinkOptionService, FriendsOrderService, BrewTrackerService, RewardsService
  My Project/           # PublishProfiles/FolderProfile.pubxml & Application settings
supabase/
  schema.sql            # Skema baseline 10 tabel, bucket menu-photos, trigger & RLS awal
  seed_menu.sql         # Seed 8 item menu & opsi kustomisasi
  migrations/           # Migrasi inkremental & hardening
  tests/                # Stub uji lokal, script uji role/Storage API (verify_role_matrix.ps1)
docs/team/              # Panduan deployment, bootstrap Admin, dan checklist E2E
```

### Urutan Migrasi yang Diterapkan di Produksi (`6` Migrasi Aktif)
1. [schema.sql](supabase/schema.sql)
2. [20261129032253_secure_order_rooms_rls_and_rpc.sql](supabase/migrations/20261129032253_secure_order_rooms_rls_and_rpc.sql)
3. [20261129032257_friends_order_room_order_sync_and_guards.sql](supabase/migrations/20261129032257_friends_order_room_order_sync_and_guards.sql)
4. [20261129032300_enable_realtime_publication_friends_order.sql](supabase/migrations/20261129032300_enable_realtime_publication_friends_order.sql)
5. [20261129032405_security_hardening.sql](supabase/migrations/20261129032405_security_hardening.sql)
6. [20261129040000_admin_staff_role_separation.sql](supabase/migrations/20261129040000_admin_staff_role_separation.sql)
7. [20261129142000_restrict_orders_update_columns.sql](supabase/migrations/20261129142000_restrict_orders_update_columns.sql)
8. [seed_menu.sql](supabase/seed_menu.sql)

*(Catatan: [20261128_sweet_rewards_redeem_rpc.sql](supabase/migrations/20261128_sweet_rewards_redeem_rpc.sql) belum diterapkan ke produksi sehingga fitur penukaran reward tetap terkunci di aplikasi.)*

---

## 4. Cara Build, Menjalankan Lokal & Publish

### Prasyarat
- Windows 10/11 (x64)
- `.NET 10 SDK` (target `net10.0-windows`)

### Konfigurasi Lokal (Jangan Commit ke Git)
1. Salin `appsettings.example.json` di root menjadi `CuppaClub/appsettings.json` (atau `appsettings.local.json` untuk development lokal; keduanya diabaikan oleh `.gitignore`).
2. Isi **Project URL** dan **Publishable / Anon Key** Supabase Anda:
   ```json
   {
     "SupabaseUrl": "https://YOUR_PROJECT_REF.supabase.co",
     "SupabaseAnonKey": "sb_publishable_YOUR_PUBLISHABLE_OR_ANON_KEY"
   }
   ```
3. **Dilarang keras** memasukkan `sb_secret_`, JWT `service_role`, password database, atau connection string PostgreSQL ke `appsettings.json` maupun repository.

### Perintah Build & Run
```powershell
dotnet build CuppaClub.slnx --configuration Debug
dotnet build CuppaClub.slnx --configuration Release
dotnet run --project CuppaClub/CuppaClub.vbproj
```

### Publish & Distribusi Windows (`win-x64`)
Gunakan profil resmi `FolderProfile` (target self-contained `win-x64`, `PublishSingleFile=false` agar `appsettings.json` tetap terbaca):
```powershell
dotnet publish CuppaClub/CuppaClub.vbproj -p:PublishProfile=FolderProfile
```
Lihat langkah lengkap verifikasi paket, backup database via Session Pooler, dan pemulihan di [DEPLOYMENT.md](docs/team/DEPLOYMENT.md).

---

## 5. Status Pengujian & Keterbatasan Terkini

Hasil pengujian tercatat di [E2E_VERIFICATION_CHECKLIST.md](docs/team/E2E_VERIFICATION_CHECKLIST.md):
- **Keamanan DB & Privilege (`BEGIN ... ROLLBACK`):** RLS `10/10` tabel `public`, `12/12` fungsi `SECURITY DEFINER`, pemisahan Admin/Staff/Customer, dan pembatasan `public.orders` hanya `UPDATE (status)` telah terverifikasi.
- **Manual E2E Fase 1 (Non-Destructive):** `14 PASS`, `2 PARTIAL` (`CST-05` Customer uji belum memiliki pesanan; `CST-06` katalog reward kosong), `0 FAIL`.
- **Retest Perbaikan UX:** `UX-01` (ringkasan draft tanpa JSON), `UX-02` (layout tombol modal), dan `UX-03` (tombol `Muat Ulang`) berstatus **`FIXED & VERIFIED`** (`PASS`).
- **Skenario belum dijalankan (`NOT TESTED`):** Fase 2 write di produksi (`CST-04`, `STF-04`, `ADM-03`, `ADM-04`, `ADM-05`), pengecualian risiko produksi (`EXC-01`–`EXC-03`), serta uji HTTP end-to-end Storage API menggunakan [verify_role_matrix.ps1](supabase/tests/verify_role_matrix.ps1).
- **Konten produksi yang belum lengkap:** Foto 8 item menu (`UX-04`) dan data `reward_catalog` (`UX-05`) masih kosong dan menunggu pengisian oleh Admin.

---

## 6. Dokumentasi Terkait

- [Panduan Publish, Backup & Deployment](docs/team/DEPLOYMENT.md)
- [Prosedur Bootstrap Admin & Pemisahan Role](docs/team/ADMIN_BOOTSTRAP.md)
- [Checklist & Hasil Pengujian Manual E2E](docs/team/E2E_VERIFICATION_CHECKLIST.md)
- [Panduan Handoff Tim Pengembangan](docs/team/README.md)
