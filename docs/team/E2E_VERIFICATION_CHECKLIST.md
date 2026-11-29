# Checklist Persiapan & Pengujian End-to-End CuppaClub

Dokumen ini berisi panduan persiapan akun uji lokal, pengujian otomatis Storage API & matriks role, serta checklist pengujian GUI aplikasi desktop [CuppaClub.exe](file:///C:/projek_vispro_kel3_CuppaClub/Release/CuppaClub-win-x64/CuppaClub.exe).

## 1. Persiapan Akun Uji (Tahap B)

Siapkan 3 akun pada proyek Supabase produksi tanpa mengubah atau mereset password akun produksi milik pengguna lain:

1. **Admin:** `ajafikri999@gmail.com` (sudah berstatus `admin` pada `public.profiles`).
2. **Akun Uji Staff:** satu akun khusus pengujian yang berstatus `staff` di `public.profiles`. Jika perlu dibuat baru oleh pemilik proyek, daftarkan lewat UI **Daftar** aplikasi lalu promosikan via `public.set_user_role(<user-id>, 'staff')` menggunakan sesi Admin.
3. **Akun Uji Customer:** satu akun khusus pengujian yang berstatus `customer` di `public.profiles`.

Aturan keamanan kredensial:
- Jangan menyimpan password, access token, maupun `service_role` key ke repository, `appsettings.json`, maupun file log.
- Gunakan input lokal melalui mode `-Interactive` (prompt tersembunyi `Read-Host -AsSecureString`) atau environment variable sementara pada sesi terminal aktif saja.

## 2. Pengujian Otomatis Storage API & Matriks Role (Tahap A)

Skrip [verify_role_matrix.ps1](file:///C:/projek_vispro_kel3_CuppaClub/CuppaClub/supabase/tests/verify_role_matrix.ps1) memverifikasi:
- Fungsi role `is_admin()` dan `is_staff()` untuk Admin, Staff, dan Customer.
- Admin dapat membuat & mengubah harga `menu_items` (record uji sementara dihapus otomatis di blok `finally`).
- **Storage API bucket `menu-photos`** pada objek uji sementara khusus (`verify-test/role-matrix-*.png`, tidak menyentuh foto menu produksi):
  - **Admin:** `POST` upload (hash cocok PNG v1), `PUT` update/replace (hash cocok PNG v2), dan `DELETE` hapus (GET publik menjadi `400`/`404`).
  - **Staff:** `POST` upload ditolak, `PUT` replace ditolak dan hash objek tetap v2, `DELETE` ditolak dan objek tetap utuh.
  - **Customer:** `POST` upload ditolak, `PUT` replace ditolak dan hash objek tetap v2, `DELETE` ditolak dan objek tetap utuh.
- **Pembatasan `orders` & eskalasi role:** Staff dapat membaca antrean `orders` tetapi `PATCH orders.discount_amount` ditolak (`401`/`403`); Staff & Customer ditolak saat menulis `menu_items` atau memanggil `set_user_role`; Customer ditolak saat mencoba mengubah `profiles.role` sendiri.

### Cara Menjalankan secara Aman di PowerShell Lokal

**Opsi 1 - Prompt Interaktif Tersembunyi (Disarankan):**
```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\supabase\tests\verify_role_matrix.ps1 -Interactive
```
*(URL dan Anon/Publishable key otomatis dibaca dari `CuppaClub\appsettings.json` jika belum diset di environment; email dan password diminta lewat prompt tanpa ditampilkan.)*

**Opsi 2 - Environment Variable Sementara (Bersihkan Setelah Selesai):**
```powershell
$cfg = Get-Content ".\CuppaClub\appsettings.json" | ConvertFrom-Json
$env:CUPPACLUB_SUPABASE_URL = $cfg.SupabaseUrl
$env:CUPPACLUB_SUPABASE_ANON_KEY = $cfg.SupabaseAnonKey
$env:TEST_ADMIN_EMAIL = "ajafikri999@gmail.com"
$env:TEST_ADMIN_PASSWORD = (Read-Host "Password Admin" -AsSecureString | ForEach-Object { [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($_)) })
$env:TEST_STAFF_EMAIL = "<email-staff-uji>"
$env:TEST_STAFF_PASSWORD = (Read-Host "Password Staff Uji" -AsSecureString | ForEach-Object { [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($_)) })
$env:TEST_CUSTOMER_EMAIL = "<email-customer-uji>"
$env:TEST_CUSTOMER_PASSWORD = (Read-Host "Password Customer Uji" -AsSecureString | ForEach-Object { [Runtime.InteropServices.Marshal]::PtrToStringAuto([Runtime.InteropServices.Marshal]::SecureStringToBSTR($_)) })

powershell -NoProfile -ExecutionPolicy Bypass -File .\supabase\tests\verify_role_matrix.ps1

Remove-Item Env:TEST_ADMIN_PASSWORD, Env:TEST_STAFF_PASSWORD, Env:TEST_CUSTOMER_PASSWORD, Env:CUPPACLUB_SUPABASE_ANON_KEY -ErrorAction SilentlyContinue
```

## 3. Checklist Pengujian GUI Aplikasi Desktop (`CuppaClub.exe`) (Tahap C)

Jalankan aplikasi dari folder rilis bersih (`C:\projek_vispro_kel3_CuppaClub\Release\CuppaClub-win-x64\CuppaClub.exe`) lalu catat hasil `[ ] PASS / FAIL` untuk setiap peran:

### A. Login sebagai Admin (`ajafikri999@gmail.com`)
- [ ] Login berhasil; banner/profil menampilkan status Admin dan tombol konfigurasi Supabase tersedia di sidebar.
- [ ] **Café Menu Gallery:** tombol `+ Tambah Menu`, `Edit`, serta toggle ketersediaan tampil dan berfungsi.
- [ ] **Tambah/Edit Menu & Harga:** menambah item uji sementara (atau mengubah harga item uji lalu kembalikan), memastikan perubahan tersimpan dan tampil ulang setelah muat ulang.
- [ ] **Upload Foto Menu:** memilih foto PNG/JPG pada editor menu berhasil mengunggah ke bucket `menu-photos` dan menampilkan gambar produk.
- [ ] **Hapus Menu & Kelola Reward (`Catatan UI vs Database`):** penghapusan baris `menu_items` dan manajemen `reward_catalog` di-enforce oleh policy Admin pada server (belum tersedia form hapus menu / editor reward khusus di GUI desktop saat ini; verifikasi via API/Dashboard jika diuji, dan pastikan tombol `Tukar reward` pada `Sweet Rewards Club` tetap nonaktif selama `RedeemBackendApproved = False`).
- [ ] **Live Brew Tracker:** antrean pesanan terbaca dan kontrol pembaruan status (`Waiting` -> `Preparing` -> `Ready` -> `Completed`) berfungsi.
- [ ] Bersihkan item/foto uji setelah selesai agar katalog produksi tetap rapi.

### B. Login sebagai Staff (Akun Staff Uji)
- [ ] Login berhasil; tombol pengaturan koneksi Supabase tersembunyi (`AppSession.IsAdmin = False`).
- [ ] **Café Menu Gallery:** tombol `+ Tambah Menu`, `Edit`, toggle ketersediaan, serta upload foto **tidak tampil / tidak dapat diakses**.
- [ ] **Sweet Rewards Club:** tidak ada kontrol pengelolaan katalog reward.
- [ ] **Live Brew Tracker:** antrean pesanan tampil dan Staff dapat memajukan status pesanan uji secara berurutan (`Waiting` -> `Preparing` -> `Ready` -> `Completed`).
- [ ] **Perlindungan Nominal & Kepemilikan:** tidak ada kontrol ubah `customer_id`, `discount_amount`, `subtotal`, maupun `total_amount` di GUI, dan percobaan langsung ke API `orders` ditolak server (`401`/`403`).

### C. Login sebagai Customer (Akun Customer Uji)
- [ ] Login berhasil sebagai Customer (`IsAdmin = False`, `IsStaff = False`); tombol pengaturan Supabase dan panel aksi katalog tersembunyi.
- [ ] **Café Menu Gallery:** dapat melihat, mencari, memfilter kategori, dan membuka detail item menu.
- [ ] **My Drink Creator:** dapat memilih minuman tersedia, mengatur ukuran/topping/gula/es/catatan, melihat kalkulasi harga, serta mengirim draft ke keranjang room.
- [ ] **Friends Order Room:** dapat membuat room baru atau bergabung memakai kode room, menambahkan item dari draft/katalog dengan total dihitung server, melihat anggota & ringkasan order, serta host dapat mengunci room.
- [ ] **Live Brew Tracker:** hanya melihat daftar & riwayat pesanannya sendiri (atau room yang diikuti); tombol/aksi perubahan status pesanan **tidak tersedia**.
- [ ] **Sweet Rewards Club:** katalog & riwayat poin tampil; tombol `Tukar reward` tetap nonaktif hingga backend redeem disetujui.
- [ ] Logout & ganti akun membersihkan session dan cache tampilan tanpa menyisakan hak akses role sebelumnya.
