# Prosedur Bootstrap Admin dan Pemisahan Role CuppaClub

Dokumen ini menjelaskan arsitektur hak akses **Admin**, **Staff**, dan **Customer** serta prosedur aman untuk menyiapkan akun Admin awal di proyek Supabase CuppaClub.

## 1. Pembagian Kewenangan Role

| Role | Kewenangan UI & Database |
|---|---|
| `customer` | Membuat pesanan, mengustomisasi minuman, membuat/bergabung room pemesanan, melihat pesanan dan profil miliknya sendiri. Registrasi publik (`SignUpAsync` dan trigger `handle_new_user`) selalu menetapkan role `customer` dan mengabaikan `user_metadata`. |
| `staff` | Seluruh kewenangan `customer` terkait melihat antrean pesanan (`Live Brew Tracker`) dan memperbarui status pesanan secara berurutan (`Waiting` -> `Preparing` -> `Ready` -> `Completed`). Tidak dapat mengubah katalog menu, harga, atau foto menu setelah migrasi `20261129040000_admin_staff_role_separation.sql` diterapkan. |
| `admin` | Kewenangan penuh operasional: mengelola katalog menu, harga, kategori, ketersediaan, upload/hapus foto pada bucket `menu-photos`, pengaturan koneksi Supabase di aplikasi, pengelolaan role Staff, serta akses antrean pesanan (`is_staff()` mengembalikan `true` untuk `staff` dan `admin`). |

## 2. Prosedur Bootstrap Admin Pertama (Supabase Dashboard)

Karena registrasi publik selalu menghasilkan role `customer` dan kebijakan `profiles_update_self_display_name` menolak perubahan kolom `role` dari client, akun Admin pertama **harus** ditetapkan langsung oleh pemilik proyek di **Supabase Dashboard -> SQL Editor**:

1. Daftarkan akun Admin melalui aplikasi CuppaClub atau **Authentication -> Users** di Dashboard Supabase (pastikan baris `public.profiles` sudah dibuat oleh trigger `on_auth_user_created`).
2. Pastikan backup database terbaru sudah tersedia (**Database -> Backups**).
3. Jalankan SQL berikut di **SQL Editor** dengan mengganti `<email-admin>`:

```sql
update public.profiles
set role = 'admin'
where lower(email) = lower('<email-admin>');

select id, email, role
from public.profiles
where lower(email) = lower('<email-admin>');
```

4. Jangan memasukkan kredensial Admin ke repository Git, `appsettings.json`, maupun kode aplikasi.

## 3. Pengelolaan Akun Staff oleh Admin

Setelah migrasi `20261129040000_admin_staff_role_separation.sql` diterapkan pada database (setelah verifikasi backup), Admin dapat mengubah role pengguna lain antara `customer` dan `staff` lewat RPC server-side `public.set_user_role(p_target_user_id, p_new_role)`:

- RPC memverifikasi `public.is_admin()` di server.
- Hanya mengizinkan target role `'customer'` atau `'staff'` (promosi `admin` baru tetap hanya melalui SQL Editor pemilik proyek).
- Mencegah Admin menurunkan role dirinya sendiri maupun mengubah role akun `'admin'` lain melalui RPC.

## 4. Checklist Sebelum & Sesudah Penerapan Migrasi ke Produksi

1. **Verifikasi Backup (Wajib sebelum deploy):**
   - Pastikan backup harian/point-in-time terbaru tersedia di **Supabase Dashboard -> Database -> Backups**.
   - Jangan menjalankan migrasi `20261129040000_admin_staff_role_separation.sql` ke produksi sebelum backup terverifikasi.
2. **Verifikasi SQL Pasca-Migrasi:**
   ```sql
   select proname, prosecdef, proconfig
   from pg_proc
   where pronamespace = 'public'::regnamespace
     and proname in ('is_admin', 'is_staff', 'set_user_role')
   order by proname;

   select schemaname, tablename, policyname, cmd
   from pg_policies
   where (schemaname = 'public' and tablename in ('menu_items', 'menu_options', 'reward_catalog'))
      or (schemaname = 'storage' and tablename = 'objects' and policyname like 'menu_photos_%')
   order by schemaname, tablename, policyname;
   ```
3. **Verifikasi Live API dengan Akun Uji:**
   - Siapkan environment variable akun uji terpisah (`CUPPACLUB_SUPABASE_URL`, `CUPPACLUB_SUPABASE_ANON_KEY`, `TEST_ADMIN_EMAIL`, `TEST_ADMIN_PASSWORD`, `TEST_STAFF_EMAIL`, `TEST_STAFF_PASSWORD`, `TEST_CUSTOMER_EMAIL`, `TEST_CUSTOMER_PASSWORD`, opsional `TEST_TARGET_CUSTOMER_ID`), lalu jalankan:
   ```powershell
   powershell -ExecutionPolicy Bypass -File .\supabase\tests\verify_role_matrix.ps1
   ```

## 5. Status Final Verifikasi Keamanan Database (29 November 2026)

1. **Bootstrap Admin & Pemisahan Role (`20261129040000_admin_staff_role_separation.sql`) - `PASS`:**
   - Akun `ajafikri999@gmail.com` ditetapkan sebagai `'admin'`.
   - Policy tulis pada `menu_items`, `menu_options`, `reward_catalog`, dan `storage.objects` (`menu-photos`) dibatasi hanya untuk `public.is_admin()`.
   - Seluruh 10 tabel `public` mengaktifkan RLS; seluruh 12 fungsi `SECURITY DEFINER` mengunci `search_path` dan mencabut `EXECUTE` dari `public` dan `anon`.
2. **Pembatasan Kolom `UPDATE` & Privilege `public.orders` (`20261129142000_restrict_orders_update_columns.sql`) - `PASS`:**
   - Seluruh privilege langsung (`SELECT`, `INSERT`, `UPDATE`, `DELETE`, `TRUNCATE`, `REFERENCES`, `TRIGGER`) dicabut dari `PUBLIC` dan `anon`.
   - Privilege `UPDATE` tingkat tabel dicabut dari `authenticated` dan digantikan dengan `GRANT UPDATE (status) ON TABLE public.orders TO authenticated` bersama RLS `orders_staff_update`.
   - Verifikasi `has_table_privilege`, `has_column_privilege`, serta simulasi `BEGIN; ... ROLLBACK;` memastikan Staff hanya dapat mengubah kolom `status`, Customer ditolak mengubah semua kolom, trigger perhitungan total & riwayat status (`SECURITY DEFINER`) tetap berjalan normal, dan perubahan data sensitif (`customer_id`, `discount_amount`, `subtotal`, `total_amount`, `order_number`, `payment_status`, `payment_method`, `room_id`) oleh Staff/Customer/Admin langsung via tabel ditolak (`42501`).
   - Jika kelak Admin membutuhkan pembaruan transaksi di luar `status`, buat RPC `SECURITY DEFINER` terpisah dengan verifikasi `public.is_admin()`.
3. **Storage API HTTP End-to-End & Uji Login Aplikasi Desktop - `BLOCKED` (menunggu kredensial akun uji):**
   - Pengujian HTTP `POST`/`PATCH`/`DELETE` Storage bucket `menu-photos` melalui `verify_role_matrix.ps1` serta pengujian login interaktif Admin/Staff/Customer di aplikasi desktop `CuppaClub.exe` memerlukan password akun uji yang disuplai secara lokal oleh pemilik proyek tanpa disimpan di repository.

