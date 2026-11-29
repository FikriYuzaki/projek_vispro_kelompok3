# CuppaClub - Aplikasi Manajemen Coffee Shop Desktop

Aplikasi desktop manajemen coffee shop berbasis **VB.NET Windows Forms** (`.NET 10`) dan **Supabase / PostgreSQL** yang dikembangkan sebagai proyek mata kuliah **Pemrograman Visual (Kelompok 3)**. CuppaClub menghubungkan pengalaman pemesanan pelanggan di gerai dengan operasional barista/kasir dan pengelolaan katalog oleh Admin dalam satu aplikasi terintegrasi.

---

## 1. Tentang Proyek

CuppaClub dirancang untuk menyatukan alur layanan kedai kopi modern di desktop Windows, mencakup otentikasi berbasis peran, katalog menu dengan foto produk, kustomisasi minuman, pemesanan kelompok (*Friends Order Room*), pelacakan status pembuatan minuman secara langsung (*Live Brew Tracker*), simulasi konfirmasi pembayaran kasir, serta sistem loyalitas poin (*Sweet Rewards Club*).

---

## 2. Fitur Utama

1. **Authentication & Role Management (`AuthService`, `LoginForm`):**
   - Pendaftaran dan masuk menggunakan email & password Supabase Auth.
   - Pemisahan peran `customer`, `staff`, dan `admin` langsung dari database (`public.profiles.role`), termasuk pembatasan kontrol UI dan RLS server-side.
2. **Menu Gallery (`MenuGalleryControl`, `MenuService`, `MenuItemEditorForm`):**
   - Katalog kategori *Coffee*, *Non-Coffee*, *Pastry*, dan *Dessert* dengan pencarian real-time, filter kategori, toggle item habis, dan panel detail.
   - Pengelolaan menu (tambah, ubah, atur ketersediaan, upload foto ke bucket `menu-photos` format JPG/JPEG/PNG maks 2 MB) dibatasi khusus untuk **Admin**.
   - Delapan aset foto menu asli berlisensi terbuka tersedia pada [assets/menu-photos/](assets/menu-photos/) beserta kredit pada [MENU_PHOTO_CREDITS.md](docs/assets/MENU_PHOTO_CREDITS.md) *(menunggu upload ke bucket `menu-photos` Production oleh Admin)*.
3. **My Drink Creator (`DrinkCreatorControl`, `DrinkOptionService`, `PrivateOrderService`):**
   - Kustomisasi opsi terstruktur per item menu (ukuran, gula, es, jenis susu, topping, tambahan espresso), jumlah, dan catatan.
   - Kalkulasi harga dasar + tambahan opsi otomatis, dialog ringkasan draft bebas JSON teknis (`DrinkDraftPreviewDialog`), penyimpanan draft terisolasi per akun (`DrinkDraftHandoff`), tombol **Pesan Sendiri** (*Private Checkout* langsung ke `public.orders` via RPC `create_private_order` dengan validasi harga server), serta tombol navigasi cepat **Buka Friends Order**.
4. **Friends Order Room (`FriendsOrderControl`, `FriendsOrderService`):**
   - Pembuatan room pemesanan grup dengan kode undangan acak 8 karakter, bergabung lewat kode melalui RPC `join_room_by_code`, daftar pesanan per anggota, dan sinkronisasi total grup.
   - Anggota dapat menghapus item miliknya sendiri selama room masih berstatus `Open` via RPC `delete_own_room_order_item` (dengan validasi kepemilikan & status room di server serta hitung ulang subtotal/total otomatis).
   - Host memiliki kendali manajemen room: **Batalkan Room** (saat `Open`, via `cancel_order_room` tanpa menghapus histori order), **Arsipkan Room** (ketika order `Completed`, via `archive_order_room`, dilengkapi filter **Tampilkan arsip**), dan **Hapus Room** permanen khusus room kosong tanpa pesanan/anggota lain (`delete_empty_order_room`).
   - Validasi harga dan opsi item oleh trigger server PostgreSQL (`enforce_order_item_pricing_and_options`), penguncian room oleh host (`open -> locked`), serta pengiriman pesanan grup via RPC `submit_room_order` (`locked -> submitted`) dan tombol navigasi **Pantau Pesanan** ke Live Brew Tracker.
5. **Live Brew Tracker (`BrewTrackerControl`, `BrewTrackerService`):**
   - Pemantauan antrean berurutan `Waiting -> Preparing -> Ready -> Completed` beserta pencatatan riwayat otomatis (`public.order_status_history`).
   - Memisahkan label `Pesanan Grup` dari pesanan solo; menyaring agar pesanan grup yang masih `open`/`locked` belum masuk antrean Staff sebelum `submitted`.
   - Dukungan pembaruan Supabase Realtime disertai *fallback polling* setiap 25 detik dan *reconnect* 15 detik bila koneksi Realtime terganggu.
6. **Payment Simulation (`ConfirmOrderPaymentSimAsync` & panel aksi Staff):**
   - Staff dan Admin dapat mengonfirmasi pembayaran **simulasi kasir** (`payment_status = 'paid_sim'`) melalui RPC `confirm_order_payment_sim` dengan validasi idempotent dan tampilan penegasan bahwa fitur ini **bukan transaksi pembayaran uang nyata**.
   - Customer dilarang mengubah kolom `payment_status` maupun nominal order.
7. **Sweet Rewards Club (`SweetRewardsControl`, `RewardsService`, `SweetRewardsPolicy`):**
   - Menampilkan saldo poin yang dihitung dari ledger `public.reward_transactions`, daftar `public.reward_catalog`, serta riwayat poin (`Poin masuk`, `Penukaran`, `Penyesuaian`).
   - Kebijakan backend (`20261129181000`) menetapkan `1 poin per Rp5.000`, aktif ketika `paid_sim` **dan** `Completed`, reversal khusus Admin dengan audit lengkap, serta pemblokiran penukaran saat saldo negatif/kurang/habis.
   - **Status saat ini:** Katalog awal `100/250/350` poin (`20261129161913`) dan migrasi backend earn/redeem/reversal (`20261129181000`) sudah diterapkan di Production; penukaran poin sengaja dinonaktifkan baik di UI (`RewardsService.RedeemBackendApproved = False`) maupun pada privilege klien backend melalui migrasi pending `20261130020000`.

---

## 3. Pembagian Peran Pengguna (User Roles)

| Peran | Hak Akses Aplikasi & Database | Batasan Keamanan |
|---|---|---|
| **Customer** (`customer`) | Membaca menu tersedia, mengkustomisasi minuman, mengirim pesanan pribadi (`create_private_order`), membuat/bergabung Friends Order Room, menghapus item sendiri saat `Open`, mengelola/mengunci/mengirim room milik sendiri, memantau pesanan milik sendiri/room, melihat saldo & riwayat poin sendiri. | Role default semua pendaftaran baru; tidak dapat mengubah `profiles.role`, `orders.status`, `orders.payment_status`, nominal order, menghapus item milik pengguna lain, atau melihat pesanan Customer lain. |
| **Staff** (`staff`) | Melihat antrean order solo dan group order yang sudah `submitted`, memajukan status `Waiting -> Preparing -> Ready -> Completed`, mengonfirmasi pembayaran simulasi (`confirm_order_payment_sim`). | Tidak dapat mengelola katalog menu/opsi, foto `menu-photos`, `reward_catalog`, role pengguna, maupun melakukan `reverse_reward_earn`. |
| **Admin** (`admin`) | Seluruh hak Staff ditambah manajemen `menu_items`, `menu_options`, upload foto bucket `menu-photos`, pengaturan koneksi Supabase di aplikasi, serta mengubah peran `customer <-> staff` melalui RPC `set_user_role`. | Tidak dapat menurunkan peran dirinya sendiri atau memodifikasi akun `admin` lain lewat RPC. |

---

## 4. Technology Stack

- **Bahasa & UI:** VB.NET (`Option Strict On`), Windows Forms (`.NET 10.0-windows`, `PerMonitorV2`)
- **Backend & Database:** Supabase (Auth, PostgREST, Realtime, Storage) + PostgreSQL 18
- **SDK Client:** `Supabase` NuGet `8.12.0`
- **Pengujian Lokal:** `xUnit` (`CuppaClub.Tests`) + skrip uji transaksional PostgreSQL 18 (`psql`)

---

## 5. Arsitektur Aplikasi

```text
[Forms / UserControls]  ──▶  [Services (Business & Guard)]  ──▶  [Supabase SDK 8.12.0]
  MenuGalleryControl           MenuService / DrinkOptionService     PostgREST (RLS + Triggers)
  DrinkCreatorControl          FriendsOrderService                  Auth JWT (auth.uid)
  FriendsOrderControl          BrewTrackerService                   RPC (SECURITY DEFINER)
  BrewTrackerControl           RewardsService / SweetRewardsPolicy  Realtime (supabase_realtime)
  SweetRewardsControl          AuthService / AppSession             Storage (menu-photos)
```

Operasi sensitif (keanggotaan room via kode undangan, validasi harga dan opsi item, transisi `submit_room_order`, konfirmasi `confirm_order_payment_sim`, pemberian poin, reversal Admin, dan penukaran reward) dijalankan melalui trigger serta fungsi PostgreSQL `SECURITY DEFINER` dengan `search_path` terkunci agar tidak dapat dimanipulasi dari sisi klien desktop.

---

## 6. Struktur Proyek

```text
CuppaClub.slnx
appsettings.example.json
assets/
  menu-photos/                  # 8 foto menu asli terkompresi (JPG 960x600)
CuppaClub/
  Core/                         # AppConfig, AppSession, AppTheme, FeatureRegistry
  Features/                     # 5 modul UserControl + ComingSoonControl
  Forms/                        # FrmMain, LoginForm, MenuItemEditorForm, SupabaseConfigForm
  Models/                       # DTO & model PostgREST
  Services/                     # AuthService, MenuService, DrinkOptionService, FriendsOrderService,
                                # BrewTrackerService, RewardsService, SweetRewardsPolicy, SupabaseClientProvider
  My Project/                   # FolderProfile.pubxml (Publish win-x64)
CuppaClub.Tests/                # Proyek unit test & simulator in-memory xUnit
docs/
  assets/MENU_PHOTO_CREDITS.md  # Sumber, lisensi & status upload 8 foto menu
  team/                         # Panduan deploy, bootstrap admin, proposal rewards, checklist E2E
  finalization/                 # Laporan final proyek
supabase/
  schema.sql                    # Skema dasar 10 tabel, bucket menu-photos & RLS baseline
  seed_menu.sql                 # Seed awal 8 item menu & opsi
  migrations/                   # 11 migrasi lokal (9 aktif di Production + 2 menunggu persetujuan)
  tests/                        # Uji PostgreSQL lokal & verifikasi matrix role
```

---

## 7. Prasyarat Lingkungan

- Sistem operasi **Windows 10 / Windows 11 (x64)**
- **.NET 10 SDK** (untuk build, test, dan publish) atau **.NET Desktop Runtime** (jika menjalankan paket rilis self-contained tidak diperlukan runtime terpisah)
- Koneksi internet ke proyek Supabase aktif (`SupabaseUrl` HTTPS dan publishable/anon key)
- Opsional (untuk uji database lokal): PostgreSQL 18 (`psql`, `initdb`, `pg_ctl`)

---

## 8. Instalasi & Konfigurasi Awal

1. Clone repository dan masuk ke direktori proyek:
   ```powershell
   git clone https://github.com/FikriYuzaki/projek_vispro_kelompok3.git
   cd projek_vispro_kelompok3
   ```
2. Restore dependensi dan buka `CuppaClub.slnx` di Visual Studio 2026 atau gunakan `.NET CLI`:
   ```powershell
   dotnet restore CuppaClub.slnx
   ```
3. Salin [appsettings.example.json](appsettings.example.json) menjadi `CuppaClub/appsettings.json` *(file diabaikan oleh `.gitignore`, jangan pernah di-commit)* dan isi nilai konfigurasi proyek Anda:
   ```json
   {
     "SupabaseUrl": "https://YOUR_PROJECT_REF.supabase.co",
     "SupabaseAnonKey": "sb_publishable_YOUR_PUBLISHABLE_OR_ANON_KEY"
   }
   ```
   **Peringatan keamanan:** Dilarang keras memasukkan key `sb_secret_`, JWT `service_role`, password database, atau connection string PostgreSQL ke `appsettings.json` maupun repository.

---

## 9. Penyiapan Database & Migrasi

Skema dan migrasi berada di folder [supabase/](supabase/).

1. **Baseline & 9 Migrasi Aktif Production:**
   1. [schema.sql](supabase/schema.sql)
   2. [20261129032253_secure_order_rooms_rls_and_rpc.sql](supabase/migrations/20261129032253_secure_order_rooms_rls_and_rpc.sql)
   3. [20261129032257_friends_order_room_order_sync_and_guards.sql](supabase/migrations/20261129032257_friends_order_room_order_sync_and_guards.sql)
   4. [20261129032300_enable_realtime_publication_friends_order.sql](supabase/migrations/20261129032300_enable_realtime_publication_friends_order.sql)
   5. [20261129032405_security_hardening.sql](supabase/migrations/20261129032405_security_hardening.sql)
   6. [20261129040000_admin_staff_role_separation.sql](supabase/migrations/20261129040000_admin_staff_role_separation.sql)
   7. [20261129142000_restrict_orders_update_columns.sql](supabase/migrations/20261129142000_restrict_orders_update_columns.sql)
   8. [20261129161913_seed_sweet_rewards_catalog_initial.sql](supabase/migrations/20261129161913_seed_sweet_rewards_catalog_initial.sql) (representasi historis seed katalog awal Sweet Rewards 100/250/350 poin, sudah diterapkan di Production)
   9. [20261129180000_harden_orders_rooms_and_payment_rpc.sql](supabase/migrations/20261129180000_harden_orders_rooms_and_payment_rpc.sql) (isolasi antrean Staff hingga `submitted`, `submit_room_order`, `confirm_order_payment_sim`, penguncian transisi room; sudah diterapkan di Production)
   10. [20261129181000_sweet_rewards_earn_redeem_reversal.sql](supabase/migrations/20261129181000_sweet_rewards_earn_redeem_reversal.sql) (menggantikan draft `20261128_sweet_rewards_redeem_rpc.sql`: earn 1 poin/Rp5.000, reversal Admin, redeem atomik & idempotent, ledger immutable, FK `ON DELETE RESTRICT`; sudah diterapkan di Production)
   11. [seed_menu.sql](supabase/seed_menu.sql)
2. **Dua Migrasi Lokal Menunggu Persetujuan & Penerapan ke Production:**
   - [20261130010000_private_checkout_item_delete_and_room_management.sql](supabase/migrations/20261130010000_private_checkout_item_delete_and_room_management.sql) (`create_private_order`, `delete_own_room_order_item`, kolom `archived_at` + trigger guard, `cancel_order_room`, `archive_order_room`, `delete_empty_order_room`, serta pencabutan privilege `DELETE` langsung pada `order_items`/`order_rooms`)
   - [20261130020000_revoke_redeem_reward_from_clients.sql](supabase/migrations/20261130020000_revoke_redeem_reward_from_clients.sql) (mencabut privilege `EXECUTE` fungsi `redeem_reward(uuid, uuid)` dari `PUBLIC`, `anon`, dan `authenticated` agar penukaran reward terkunci di level backend hingga disetujui)

Panduan lengkap bootstrap Admin pertama, konfigurasi runtime, backup `pg_dump`, dan pemulihan tersedia di [DEPLOYMENT.md](docs/team/DEPLOYMENT.md) dan [ADMIN_BOOTSTRAP.md](docs/team/ADMIN_BOOTSTRAP.md).

---

## 10. Build, Menjalankan & Publish Windows x64

```powershell
# Build Debug dan Release
dotnet build CuppaClub/CuppaClub.vbproj -c Debug
dotnet build CuppaClub/CuppaClub.vbproj -c Release

# Jalankan aplikasi desktop
dotnet run --project CuppaClub/CuppaClub.vbproj

# Publish paket distribusi self-contained win-x64
dotnet publish CuppaClub/CuppaClub.vbproj -p:PublishProfile=FolderProfile
```

Target `ValidatePackagedSupabaseConfig` di [CuppaClub.vbproj](CuppaClub/CuppaClub.vbproj) otomatis membatalkan publish jika `CuppaClub/appsettings.json` belum ada, memakai placeholder, bukan HTTPS, atau mengandung secret key.

---

## 11. Pengujian

```powershell
# Jalankan seluruh unit test & simulator in-memory (83 tests)
dotnet test CuppaClub.Tests/CuppaClub.Tests.csproj
```

Ringkasan hasil pengujian terverifikasi pada kode saat ini:
- **Unit & Simulator In-Memory (`CuppaClub.Tests`):** `83/83 PASS` (transisi status Brew Tracker, format opsi tanpa JSON mentah, *Private Checkout* `PrivateOrderService`, hapus item milik sendiri & hitung ulang subtotal/total, manajemen room cancel/archive/delete kosong, validasi lock/submit room, filter antrean Staff vs `open`/`locked`/`submitted`/`solo`, kalkulasi rasio Rp5.000, guard saldo negatif/kurang/stok, simulasi idempotensi & koncurrency, isolasi draft per user, filter ekstensi foto GDI+, mapping error RPC).
- **Integrasi PostgreSQL 18.6 Lokal Disposable:**
  - Replay `schema.sql` + seluruh 11 migrasi secara kronologis sebanyak 2x (`idempotency`): `PASS`
  - [verify_feature_completion_rollback.sql](supabase/tests/verify_feature_completion_rollback.sql): `37/37` assertion `PASS`
  - [verify_private_checkout_and_room_management_rollback.sql](supabase/tests/verify_private_checkout_and_room_management_rollback.sql): `32/32` assertion `PASS` + uji paralel 2 koneksi `delete_own_room_order_item` vs `cancel_order_room` (`0` deadlock)
- **Manual E2E Fase 1 Production:** `14 PASS`, `2 PARTIAL`, `0 FAIL` tercatat di [E2E_VERIFICATION_CHECKLIST.md](docs/team/E2E_VERIFICATION_CHECKLIST.md); retest `UX-01` s.d. `UX-03` berstatus `FIXED & VERIFIED`.

---

## 12. Catatan Keamanan

- **Row Level Security (RLS) & Least Privilege:** Role `anon` hanya membaca katalog menu/opsi/reward dan tidak memiliki akses ke tabel order maupun ledger poin. Pembaruan langsung `public.orders` bagi `authenticated` dibatasi hanya ke kolom `status` untuk `is_staff()`.
- **Proteksi Ledger Loyalty:** Hak tulis langsung pada `public.reward_transactions` dicabut dari seluruh role klien; trigger `trg_reward_transactions_immutable` memblokir `UPDATE`/`DELETE`; seluruh FK diset `ON DELETE RESTRICT`. Selain itu, privilege `EXECUTE` pada RPC `redeem_reward` dicabut dari role klien (`PUBLIC`, `anon`, `authenticated`) melalui migrasi `20261130020000` (menunggu persetujuan Production) selaras dengan penguncian penukaran di UI.
- **Pembayaran Simulasi:** Status `paid_sim` melalui `confirm_order_payment_sim` hanya merupakan **simulasi pembayaran kasir** untuk keperluan demonstrasi alur kerja aplikasi dan **bukan sistem pembayaran daring atau gateway finansial sungguhan**.

---

## 13. Tim Pengembang & Kredit

Anggota Tim Kelompok 3 Pemrograman Visual (berdasarkan pembagian modul pada [FeatureRegistry.vb](CuppaClub/Core/FeatureRegistry.vb) dan [docs/team/README.md](docs/team/README.md)):

- **Fikri** (`menu-gallery`, integrasi database, keamanan, dan rilis)
- **Habil** (`drink-creator`, kustomisasi minuman & draft handoff)
- **Nisa** (`friends-order`, room pemesanan kelompok & sinkronisasi anggota)
- **Nita** (`brew-tracker`, pemantauan status & riwayat pembuatan)
- **Visel** (`sweet-rewards`, saldo loyalitas, proposal kebijakan & ledger poin)

---

## 14. Status Proyek Saat Ini

| Komponen | Status | Keterangan |
|---|---|---|
| Aplikasi Desktop & Build Debug/Release/Publish | **Siap** | `0 Warning`, `0 Error`, paket Windows x64 tervalidasi |
| Unit Test & Integrasi PostgreSQL 18 Lokal | **Lulus** | `83/83` unit test, `37/37` + `32/32` assertion SQL lokal PASS, uji paralel anti-deadlock PASS, serta idempotensi 11 migrasi 2x PASS |
| Foto 8 Menu | **Aset Siap (Upload Terblokir)** | 8 foto asli JPG `960x600` berlisensi terbuka tersedia di [assets/menu-photos/](assets/menu-photos/) + [MENU_PHOTO_CREDITS.md](docs/assets/MENU_PHOTO_CREDITS.md); menunggu upload ke bucket `menu-photos` Production |
| Migrasi Production (`20261129161913`, `20261129180000`, `20261129181000`) | **Aktif di Production** | Katalog awal `100/250/350`, hardening order/room/payment RPC, dan skema earn/redeem/reversal sudah diterapkan di Production |
| 2 Migrasi Lokal Pending (`20261130010000`, `20261130020000`) | **Teruji Lokal (Belum di Production)** | Dua migrasi lokal (dari 11 total) yang menunggu persetujuan & penerapan ke Production: private checkout/hapus item/manajemen room (`20261130010000`) serta pencabutan `EXECUTE` `redeem_reward` dari klien (`20261130020000`) |
| Sweet Rewards Redemption (UI & Backend) | **Terkunci Sengaja** | Dinonaktifkan di UI (`RedeemBackendApproved = False`) dan privilege `EXECUTE` RPC `redeem_reward` dicabut dari role klien melalui migrasi pending `20261130020000` meski katalog awal (`100/250/350`) sudah ada di Production |
| Pembayaran | **Simulasi Kasir (`paid_sim`)** | Bukan sistem pembayaran nyata |

Untuk detail pelacakan dan dokumentasi lengkap, lihat [FINAL_PROJECT_COMPLETION_REPORT.md](docs/finalization/FINAL_PROJECT_COMPLETION_REPORT.md), [DEPLOYMENT.md](docs/team/DEPLOYMENT.md), dan [SWEET_REWARDS_EARN_PROPOSAL.md](docs/team/SWEET_REWARDS_EARN_PROPOSAL.md).
