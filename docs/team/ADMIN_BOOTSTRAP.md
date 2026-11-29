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

