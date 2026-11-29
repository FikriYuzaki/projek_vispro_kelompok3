# Panduan Publish, Keamanan Rilis, Backup & Pemulihan CuppaClub (Windows)

Dokumen ini menjelaskan cara menyiapkan konfigurasi Supabase, memverifikasi skema database & role, mem-publish CuppaClub sebagai paket Windows `win-x64` self-contained yang reproducible, serta prosedur backup dan pemulihan database produksi.

---

## 1. Mengambil URL dan Publishable Key Supabase

1. Buka Dashboard proyek Supabase CuppaClub di browser.
2. Masuk ke menu **Project Settings** lalu pilih bagian **API** (atau **API Keys** pada antarmuka terbaru).
3. Salin dua nilai berikut:
   - **Project URL** (`https://<project-ref>.supabase.co`)
   - **Publishable key** (`sb_publishable_...`) atau legacy **anon public key** JWT yang kompatibel.

## 2. Menyiapkan `CuppaClub/appsettings.json` secara Lokal

File `CuppaClub/appsettings.json` diabaikan oleh `.gitignore` agar kredensial proyek tidak ikut ter-commit ke repository.

1. Salin `appsettings.example.json` di root repository menjadi `CuppaClub/appsettings.json`.
2. Isi `SupabaseUrl` dan `SupabaseAnonKey` dengan URL serta publishable/anon key proyek Supabase Anda:

```json
{
  "SupabaseUrl": "https://YOUR_PROJECT_REF.supabase.co",
  "SupabaseAnonKey": "sb_publishable_YOUR_PUBLISHABLE_OR_ANON_KEY"
}
```

3. Simpan file dengan encoding UTF-8.

Catatan kompatibilitas: nama properti JSON tetap `SupabaseAnonKey` dan mendukung key modern `sb_publishable_...` maupun legacy `anon` JWT.

## 3. Urutan Prioritas Pembacaan Konfigurasi di Runtime

Saat aplikasi berjalan, `AppConfig.Load()` pada `CuppaClub/Core/AppConfig.vb` membaca konfigurasi Supabase berurutan dari prioritas tertinggi ke terendah:

1. `%LocalAppData%\CuppaClub\supabase.json` (override lokal per user, misalnya lewat dialog **Pengaturan Supabase**).
2. `appsettings.local.json` (konfigurasi development lokal pada direktori kerja / repository).
3. Environment variables (`CUPPACLUB_SUPABASE_URL` / `SUPABASE_URL` dan `CUPPACLUB_SUPABASE_ANON_KEY` / `SUPABASE_ANON_KEY`).
4. `appsettings.json` di sebelah `CuppaClub.exe` (`AppContext.BaseDirectory`), sebagai konfigurasi bawaan hasil publish.

## 4. Skema Database & Migrasi Production

Untuk penyiapan atau audit skema database Supabase yang konsisten dengan build aplikasi saat ini, urutan file SQL di `supabase/` adalah sebagai berikut:

1. `supabase/schema.sql`
2. `supabase/migrations/20261129032253_secure_order_rooms_rls_and_rpc.sql`
3. `supabase/migrations/20261129032257_friends_order_room_order_sync_and_guards.sql`
4. `supabase/migrations/20261129032300_enable_realtime_publication_friends_order.sql`
5. `supabase/migrations/20261129032405_security_hardening.sql`
6. `supabase/migrations/20261129040000_admin_staff_role_separation.sql`
7. `supabase/migrations/20261129142000_restrict_orders_update_columns.sql`
8. `supabase/migrations/20261129161913_seed_sweet_rewards_catalog_initial.sql` (sudah diterapkan di Production)
9. `supabase/migrations/20261129180000_harden_orders_rooms_and_payment_rpc.sql` (sudah diterapkan di Production)
10. `supabase/migrations/20261129181000_sweet_rewards_earn_redeem_reversal.sql` (sudah diterapkan di Production)
11. `supabase/seed_menu.sql` (seed katalog awal 8 menu & opsi kustomisasi)

Catatan:
- `supabase/migrations/20261128_sweet_rewards_redeem_rpc.sql` telah digantikan oleh `supabase/migrations/20261129181000_sweet_rewards_earn_redeem_reversal.sql` yang sudah diterapkan di Production (bersama `20261129161913` dan `20261129180000`).
- Dua migrasi lokal (dari 11 total) yang **belum diterapkan ke Production** dan menunggu persetujuan adalah:
  1. `supabase/migrations/20261130010000_private_checkout_item_delete_and_room_management.sql` (sudah teruji di PostgreSQL 18 lokal via [verify_private_checkout_and_room_management_rollback.sql](../../supabase/tests/verify_private_checkout_and_room_management_rollback.sql)).
  2. `supabase/migrations/20261130020000_revoke_redeem_reward_from_clients.sql` (mencabut privilege `EXECUTE` fungsi `redeem_reward(uuid, uuid)` dari `PUBLIC`, `anon`, dan `authenticated` agar selaras dengan kondisi backend Production).
  Jangan menjalankan ulang `20261129161913`, `20261129180000`, maupun `20261129181000` di Production tanpa memeriksa `supabase_migrations.schema_migrations` terlebih dahulu.
- Fitur penukaran poin sengaja dinonaktifkan baik di UI (`RewardsService.RedeemBackendApproved = False`) maupun pada privilege klien backend melalui migrasi pending `supabase/migrations/20261130020000_revoke_redeem_reward_from_clients.sql`.
- Daftar aset foto menu asli terkompresi beserta lisensi dan pemetaan UUID tersedia di [MENU_PHOTO_CREDITS.md](../assets/MENU_PHOTO_CREDITS.md).

### Ringkasan Pembagian Role Produksi
- **Customer (`customer`):** membaca katalog, membuat pesanan & room, membaca pesanan/profil/riwayat miliknya sendiri; dilarang mengubah `profiles.role` maupun `orders.status`.
- **Staff (`staff`):** membaca antrean pesanan dan hanya memperbarui kolom `orders.status` (`Waiting` -> `Preparing` -> `Ready` -> `Completed`); tidak dapat mengubah katalog menu, opsi, reward catalog, bucket `menu-photos`, maupun kolom sensitif `orders` (`customer_id`, `discount_amount`, `subtotal`, `total_amount`, `order_number`, `payment_status`).
- **Admin (`admin`):** mengelola katalog `menu_items`, `menu_options`, `reward_catalog`, foto bucket `menu-photos`, manajemen role `customer <-> staff` via RPC `set_user_role`, serta antrean `orders`. Prosedur bootstrap Admin pertama dan verifikasi role tersedia pada [ADMIN_BOOTSTRAP.md](ADMIN_BOOTSTRAP.md).

## 5. Cara Build & Publish Aplikasi Windows (`win-x64`)

Target `ValidatePackagedSupabaseConfig` di `CuppaClub/CuppaClub.vbproj` otomatis memeriksa `CuppaClub/appsettings.json` sebelum publish. Jika file tidak ada, masih berisi placeholder, bukan HTTPS, atau memakai secret key (`sb_secret_` / `service_role`), publish otomatis dibatalkan.

`CuppaClub.vbproj` mendeklarasikan `<AppDesignerFolder>My Project</AppDesignerFolder>` sehingga Visual Studio dan `.NET 10 SDK` CLI sama-sama menemukan `CuppaClub/My Project/PublishProfiles/FolderProfile.pubxml` dengan konfigurasi:
- Configuration: `Release`
- Target Framework: `net10.0-windows`
- Deployment Mode: `Self-contained`
- Target Runtime: `win-x64`
- Produce single file: `false` (agar sidecar `appsettings.json` tetap terbaca)
- PublishDir: `bin\Release\net10.0-windows\win-x64\publish\`

### Prosedur Publish Reproducible dari `origin/main` (Disarankan)
Agar perubahan lokal/development di working tree tidak terbawa ke paket rilis, publish dari worktree bersih yang checkout langsung ke commit `origin/main`:

```powershell
# 1. Verifikasi worktree bersih berada pada origin/main terbaru
git -C C:\projek_vispro_kel3_CuppaClub\CuppaClub-verify-main fetch origin
git -C C:\projek_vispro_kel3_CuppaClub\CuppaClub-verify-main checkout --detach origin/main
git -C C:\projek_vispro_kel3_CuppaClub\CuppaClub-verify-main status -s -u

# 2. Build verifikasi Debug dan Release
dotnet build CuppaClub.slnx --configuration Debug --no-incremental
dotnet build CuppaClub.slnx --configuration Release --no-incremental

# 3. Salin sementara CuppaClub/appsettings.json yang valid ke worktree bersih, lalu publish
dotnet publish CuppaClub/CuppaClub.vbproj -p:PublishProfile=FolderProfile
```

Alternatif tanpa file profil (parameter CLI langsung):
```powershell
dotnet publish CuppaClub/CuppaClub.vbproj -c Release -r win-x64 --self-contained true
```

Setelah publish selesai, **hapus kembali** `appsettings.json` sementara dari worktree bersih jika tidak permanen digunakan di sana.

## 6. Validasi & Pengemasan Paket Distribusi (`CuppaClub-win-x64`)

**Penting:** jangan pernah mendistribusikan `CuppaClub.exe` secara terpisah. Sebelum menimpa paket rilis lama:

1. Backup dulu arsip distribusi lama ke direktori di luar repository (mis. `%USERPROFILE%\CuppaClub-Backups`).
2. Salin isi `bin\Release\net10.0-windows\win-x64\publish\` ke folder distribusi target **tanpa file `.pdb`** atau file sumber/development (`*.vb`, `*.vbproj`, `appsettings.local.json`).
3. Pastikan `CuppaClub.exe`, `CuppaClub.dll`, seluruh dependensi `.dll` runtime, dan `appsettings.json` (hanya `SupabaseUrl` + publishable/anon key) berada dalam satu folder.
4. Jalankan smoke test `CuppaClub.exe` secara non-destruktif untuk memastikan jendela utama terbuka normal dan terhubung ke URL Supabase tujuan.
5. Kemas seluruh isi folder distribusi menjadi `CuppaClub-win-x64.zip` dan catat nilai integritas SHA-256:
   ```powershell
   Get-FileHash -Path .\CuppaClub-win-x64.zip -Algorithm SHA256
   ```

## 7. Prosedur Backup & Pemulihan Database (PostgreSQL 18 via Session Pooler)

Proyek pada Supabase Free Plan tidak menyediakan backup harian otomatis maupun PITR, dan Direct Connection (`db.<ref>.supabase.co`) hanya menyediakan IPv6. Untuk jaringan IPv4, gunakan **Session Pooler** (port `5432`) dari **Supabase Dashboard -> Connect -> Session pooler**.

### Membuat & Memvalidasi Backup Manual
Simpan selalu di **luar** repository Git (mis. `%USERPROFILE%\CuppaClub-Backups`):

```powershell
$backupDir = Join-Path $env:USERPROFILE "CuppaClub-Backups"
New-Item -ItemType Directory -Path $backupDir -Force | Out-Null
$dumpFile = Join-Path $backupDir ("cuppaclub_production_" + (Get-Date -Format "yyyyMMdd_HHmmss") + ".dump")

$env:PGSSLMODE = "require"
# Ganti <POOLER_HOST> dan postgres.<PROJECT_REF> persis sesuai Supabase Dashboard -> Connect
& "C:\Program Files\PostgreSQL\18\bin\pg_dump.exe" `
    -W -h "<POOLER_HOST>" -p 5432 -U "postgres.<PROJECT_REF>" -d postgres `
    -Fc --no-owner --no-acl -f $dumpFile

if ($LASTEXITCODE -eq 0) {
    & "C:\Program Files\PostgreSQL\18\bin\pg_restore.exe" --list $dumpFile | Out-Null
    if ($LASTEXITCODE -eq 0) {
        Get-Item $dumpFile | Select-Object FullName, Length, LastWriteTime
        Get-FileHash -Path $dumpFile -Algorithm SHA256
    }
}
```

### Pemulihan Darurat (`pg_restore`)
1. Validasi ulang integritas file `.dump` dengan `pg_restore.exe --list` dan cocokkan SHA-256.
2. Uji restore terlebih dahulu pada database test/staging kosong jika tersedia sebelum menyentuh produksi.
3. Jalankan `pg_restore.exe` ke database target dengan opsi `--no-owner --no-acl` dan verifikasi kembali `supabase_migrations.schema_migrations`, jumlah baris inti, serta kebijakan RLS.
4. **Catatan Storage:** `pg_dump` hanya mencadangkan database PostgreSQL (metadata) dan **tidak** mencadangkan file objek pada bucket Storage `menu-photos`. Unduh/salin file bucket secara terpisah sebelum melakukan perubahan Storage besar.

## 8. Kredensial yang Dilarang Dibundel atau Disimpan di Git

Jangan pernah memasukkan nilai berikut ke `CuppaClub/appsettings.json`, dokumentasi, kode aplikasi, repository Git, atau paket distribusi EXE:
- Key berawalan `sb_secret_`
- Legacy JWT dengan role `service_role`
- Password database PostgreSQL
- Connection string PostgreSQL yang berisi password
- Password akun login Admin, Staff, maupun Customer pengujian
