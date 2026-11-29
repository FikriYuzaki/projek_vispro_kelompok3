# CuppaClub: Final Project Completion Report

**Tanggal Laporan:** 29 November 2026
**Status Akhir:** `BLOCKED` (Integrasi aplikasi lokal, migrasi SQL lokal + uji PostgreSQL 18.6 disposable, paket aset foto menu, 64/64 unit test, merge PR `#11` ke `main`, dan build release Windows `win-x64` telah selesai dan terverifikasi; penerapannya ke Supabase Production, upload foto ke bucket Storage Production, verifikasi live Realtime, dan keputusan final katalog reward masih menunggu kredensial/otorisasi Production yang berwenang.)

---

## 1. Executive Summary

Program finalisasi **CuppaClub** telah diselesaikan untuk seluruh ruang lingkup lokal, pengujian otomatis, pemaketan rilis desktop Windows (`win-x64`), pembaruan dokumentasi operasional, serta sinkronisasi kode sumber ke branch `main` pada repository `FikriYuzaki/projek_vispro_kelompok3`.

Alur end-to-end aplikasi desktop VB.NET Windows Forms (.NET 10) meliputi **My Drink Creator**, **Friends Order Room** (`open` -> `locked` -> `submitted`), **Live Brew Tracker** (`Waiting` -> `Preparing` -> `Ready` -> `Completed` dengan konfirmasi pembayaran simulasi `paid_sim`), **Menu Gallery** (dukungan format GDI+ `.jpg`/`.jpeg`/`.png`), dan kebijakan lokal **Sweet Rewards** (`1` poin per Rp5.000, pembatasan redeem saldo negatif, dan `RedeemBackendApproved = False`) kini saling terhubung melalui event navigasi terpusat pada `FeatureRegistry.vb` dan `FrmMain.vb`.

Walaupun seluruh pekerjaan lokal, build Release, dan PR `#11` telah sukses digabungkan ke `main`, status proyek secara menyeluruh diklasifikasikan sebagai **`BLOCKED`** karena sesi eksekusi ini tidak memiliki kredensial `service_role`, `PGPASSWORD`, maupun sesi login Admin untuk menyentuh database Production (`mxvgmqninjinwqnvpdhq`) atau mengunggah 8 foto menu ke Supabase Storage Production. Sesuai prinsip pelaporan yang akurat, tidak ada klaim perubahan pada lingkungan Production.

---

## 2. Project Identity & Baseline

| Properti | Nilai Terverifikasi |
| :--- | :--- |
| **Nama Aplikasi** | CuppaClub (Desktop Coffee Shop Management Application) |
| **Repository** | `https://github.com/FikriYuzaki/projek_vispro_kelompok3.git` |
| **Teknologi Utama** | VB.NET, Windows Forms, .NET 10 (`net10.0-windows`), Supabase (NuGet `Supabase` 8.12.0), PostgreSQL |
| **Baseline `main` Sebelum Program** | `14bb0f989a395092da58d92845ed519b4907a311` |
| **Commit Fitur (`feature/feature-completion-program`)** | `dd344fbf443922713f792a5b6067b1986d50566f` (`feat: complete CuppaClub workflows`) |
| **Pull Request & Merge Commit `main`** | PR `#11` merged ke `main` pada commit `8cc03d11e7996d9800a2ad8a83f55c83c67234a6` |
| **Referensi Proyek Supabase** | `mxvgmqninjinwqnvpdhq` |

---

## 3. Application Workflow Completion

Seluruh fitur utama telah diaudit, dihubungkan, dan diperbaiki pada sisi klien:

1. **Cross-Feature Navigation (`CuppaClub/Core/FeatureRegistry.vb`, `CuppaClub/Forms/FrmMain.vb`)**
   - Menambahkan event `NavigationRequested` dan method `RequestNavigation` untuk perpindahan langsung antar modul tanpa perlu membuka menu utama berulang kali.
2. **My Drink Creator -> Friends Order Room (`CuppaClub/Features/DrinkCreatorControl.vb`)**
   - Menambahkan tombol `"Buka Friends Order"` pada `DrinkDraftPreviewDialog` untuk langsung menuju ruang pesanan bersama.
3. **Friends Order Room (`CuppaClub/Features/FriendsOrderControl.vb`, `CuppaClub/Services/FriendsOrderService.vb`, `CuppaClub/Models/RoomOrderModels.vb`)**
   - Mencegah penguncian (`lock`) pada room yang belum memiliki item pesanan.
   - Menghitung `GroupTotal` dengan memperhitungkan diskon secara konsisten.
   - Menambahkan tombol `"Kirim Pesanan"` (`_submitRoomBtn`, aktif saat `room.IsLocked` untuk host/staff) yang memanggil `SubmitRoomOrderAsync` (`SubmitRoomOrderResult`), serta tombol `"Pantau Pesanan"` menuju **Live Brew Tracker**.
   - Memperluas langganan Supabase Realtime agar mendengarkan perubahan pada tabel `orders` dan `order_items`.
4. **Live Brew Tracker (`CuppaClub/Features/BrewTrackerControl.vb`, `CuppaClub/Services/BrewTrackerService.vb`)**
   - Memperbaiki bug closure variabel loop pada `RenderStaffQueue` menggunakan variabel lokal `capturedOrder`.
   - Memperbaiki `FormatOrderOptions` agar tidak menampilkan JSON mentah atau UUID, serta memperbaiki kalkulasi harga satuan menjadi `UnitBasePrice + OptionsExtraPrice`.
   - Menambahkan guard ketika konfigurasi/sesi autentikasi belum siap serta pembersihan `CancellationTokenSource`.
   - Menambahkan `FilterOrdersForStaffQueue` agar order grup yang masih berstatus `open` atau `locked` disembunyikan dari antrean aktif Staff, dan baru tampil setelah `submitted` bersama badge `"Pesanan Grup"` (serta menjaga order solo tetap terlihat).
   - Menambahkan tombol `"Konfirmasi Bayar (Sim)"` beserta `ConfirmOrderPaymentSimAsync`.
5. **Menu Gallery & Uploader (`CuppaClub/Services/MenuService.vb`, `CuppaClub/Forms/MenuItemEditorForm.vb`)**
   - Menghapus `.webp` (tidak didukung GDI+ WinForms secara native) dari `AllowedExtensions` dan `OpenFileDialog`, mempertahankan `.jpg`, `.jpeg`, dan `.png` dengan batas maksimal 2 MB dan validasi helper `IsAllowedPhotoExtension`.
6. **Sweet Rewards Policy (`CuppaClub/Services/SweetRewardsPolicy.vb`, `CuppaClub/Services/RewardsService.vb`, `CuppaClub/Features/SweetRewardsControl.vb`)**
   - Memusatkan aturan lokal pada `SweetRewardsPolicy`: rasio `1` poin per Rp5.000, pemicu earn `payment_status = 'paid_sim'` dan `status = 'Completed'`, pemblokiran redeem saat saldo negatif (`negative_balance`), serta mempertahankan guard `RewardsService.RedeemBackendApproved = False` hingga backend disetujui dan diterapkan di Production.

---

## 4. Database Migrations & Security Hardening

Dua migrasi SQL baru disiapkan di repository untuk ditinjau dan diterapkan oleh pemilik database Production:

1. **`supabase/migrations/20261129180000_harden_orders_rooms_and_payment_rpc.sql`**
   - Menghapus ketergantungan pada GUC sesi yang dapat dipalsukan oleh klien.
   - Memperketat RLS `order_rooms_host_or_staff_update` agar pembaruan langsung tabel `order_rooms` dibatasi pada transisi `status = 'open'` ke `open`, `locked`, atau `cancelled`.
   - Menambahkan fungsi helper `is_order_ready_for_staff(uuid)` untuk memastikan antrean aktif Staff hanya melihat order grup yang room-nya sudah `submitted` (selain order solo).
   - Menambahkan/memperkeras RPC `submit_room_order(uuid)` (idempoten) dan `confirm_order_payment_sim(uuid)`.
2. **`supabase/migrations/20261129181000_sweet_rewards_earn_redeem_reversal.sql`**
   - Mengonfigurasi ledger `reward_transactions` yang immutable terhadap penghapusan/manipulasi tidak sah dan mengubah foreign key ke `ON DELETE RESTRICT` agar riwayat audit tidak rusak.
   - Menambahkan mekanisme earn poin otomatis yang idempoten ketika `payment_status = 'paid_sim'` dan `status = 'Completed'` tercapai dalam urutan update apa pun, serta reversal sah yang tercatat.
   - Menyediakan RPC `redeem_reward` atomik dengan pencegahan race condition stok/saldo dan penolakan saat saldo negatif.

---

## 5. Disposable PostgreSQL 18.6 Verification Evidence

Sebelum pemaketan PR, kedua migrasi SQL telah diverifikasi secara lokal pada cluster PostgreSQL 18.6 disposable (kemudian dihentikan dan dihapus bersih, `DISPOSABLE_CLEANED=True`):

| Pengujian | Hasil Terverifikasi |
| :--- | :--- |
| Replay skema dan seluruh migrasi sebanyak 2 kali | `SCHEMA_AND_ALL_MIGRATIONS_2X_OK=True` |
| Suite `supabase/tests/verify_feature_completion_rollback.sql` | `32/32` assertion `PASS` |
| Uji balap (`race condition`) `redeem_reward` 2 koneksi paralel | `POST_RACE_BALANCE_STOCK=4\|0` (1 transaksi sukses, 1 transaksi ditolak dengan `out_of_stock`) |

---

## 6. Sweet Rewards Policy & Proposal

Dokumentasi kebijakan dan perbandingan katalog telah diperbarui pada [`docs/team/SWEET_REWARDS_EARN_PROPOSAL.md`](../team/SWEET_REWARDS_EARN_PROPOSAL.md):

- **Rasio Earn:** `1` poin per Rp5.000 (`floor(total_amount / 5000)` setelah diskon).
- **Syarat Earn:** `payment_status = 'paid_sim'` dan `status = 'Completed'`.
- **Kebijakan Saldo:** Saldo negatif hanya boleh terjadi akibat reversal yang sah dan tercatat di ledger; seluruh upaya redeem diblokir ketika saldo negatif atau tidak mencukupi.
- **Katalog Reward:** Menggunakan kandidat dasar **100 / 250 / 350 poin** (`1.89%-2.00%` rasio nilai terhadap belanja) dibanding opsi **20 / 50 / 70 poin** (`8.57%-10.40%`). Keputusan final isi katalog Production belum disetujui dan database reward belum diisi.

---

## 7. Menu Photos & Licensing

Sebanyak 8 foto nyata berlisensi terbuka (`CC0 1.0`, `CC BY 2.0`, `CC BY 4.0`, `CC BY-SA 3.0`) dari Wikimedia Commons telah diunduh, dipotong proporsional `960x600` (rasio `16:10`), dikompresi sebagai JPEG kompatibel GDI+, diverifikasi `Image.FromFile`, dan diperiksa secara visual ke folder [`assets/menu-photos/`](../../assets/menu-photos/):

| File Foto | Item `public.menu_items` (UUID) | Ukuran | Lisensi | SHA-256 |
| :--- | :--- | :--- | :--- | :--- |
| `basque-burnt-cheesecake.jpg` | `Basque Burnt Cheesecake` (`5853683c-5bd4-4a90-8f3d-2e69402a1861`) | `87,990` B (`85.9 KB`) | `CC BY 4.0` | `FEE32F94C0185D5B80BD1D765F8BA791F472BDD1AFB055CD014E868E3F4A8B4A` |
| `belgian-dark-choco.jpg` | `Belgian Dark Choco` (`ac73243b-d711-410d-b16f-54c1dc68ec0f`) | `97,062` B (`94.8 KB`) | `CC0 1.0` | `3CF3CEE6D2D9DD8EC2D49E191AC947C2A4C324C588C6F27DF8989FFF5328B133` |
| `caramel-oat-latte.jpg` | `Caramel Oat Latte` (`c24c2c70-522d-464c-a535-c36e1e308bb4`) | `66,916` B (`65.3 KB`) | `CC BY 2.0` | `67978531E32595D4C2C8B3C8142D559452CA35E531A38DD1537F2FF0F99C9817` |
| `cinnamon-sugar-brioche.jpg` | `Cinnamon Sugar Brioche` (`fdc31116-07ea-4eb7-afb3-53576dfc495e`) | `97,408` B (`95.1 KB`) | `CC0 1.0` | `8B57962A2892977923A07FC59ED7521E204B5834A3147F07C5B1CB0F40913C94` |
| `classic-tiramisu-cup.jpg` | `Classic Tiramisu Cup` (`f6e04b8a-7dbe-43b2-88bf-e1d7198bc100`) | `98,533` B (`96.2 KB`) | `CC BY 2.0` | `9FC4970B803F95B5F3EBBDCC7185C33490838C98518D155FA40889EB28CACBBC` |
| `honey-butter-croissant.jpg` | `Honey Butter Croissant` (`c888352d-e04c-44d3-a224-c121631f7c0a`) | `95,671` B (`93.4 KB`) | `CC BY-SA 3.0` | `D03762D01F9B450FA196AE7CB6C06282D2D3DD2552FCF194070438916F083066` |
| `iced-aren-brown-sugar-latte.jpg` | `Iced Aren Brown Sugar Latte` (`74c09fcc-2b8e-4bd3-abea-7a698ba65564`) | `64,494` B (`63.0 KB`) | `CC0 1.0` | `51D9AAA3836D5493E5E3B77457C075A64656A9B3D2DBCEF94548F241EC8B5B64` |
| `strawberry-cream-matcha.jpg` | `Strawberry Cream Matcha` (`3db2e436-694c-4149-988f-80addc7a1e94`) | `105,842` B (`103.4 KB`) | `CC0 1.0` | `6476F516E699C1C6975963D3C1CBE28E1B9BE36A163BC170484B41DE3A96770B` |

Atribusi fotografer dan tautan sumber tercatat di [`docs/assets/MENU_PHOTO_CREDITS.md`](../assets/MENU_PHOTO_CREDITS.md), dan pemetaan aset serta panduan upload di [`docs/team/MENU_PHOTO_ASSET_MAPPING.md`](../team/MENU_PHOTO_ASSET_MAPPING.md).

---

## 8. Documentation & README Verification

- **`README.md`:** Diperbarui lengkap menjadi 15 bagian terstruktur (identitas aplikasi, arsitektur, alur fitur, setup lokal, konfigurasi aman, migrasi, pengujian, publikasi release, status Production, dan tautan ke seluruh dokumen tim). Seluruh tautan Markdown internal telah diverifikasi (`0` tautan rusak setelah pembuatan laporan akhir ini).
- **`docs/team/DEPLOYMENT.md`:** Diperbarui untuk mencerminkan alur publish `FolderProfile`, kehati-hatian penanganan `appsettings.json`, migrasi SQL terbaru, dan prosedur backup Production.
- **`git diff --check`:** Lulus bersih (`exit code 0`).

---

## 9. Automated Unit Tests

Suite pengujian [`CuppaClub.Tests/CuppaClub.Tests.csproj`](../../CuppaClub.Tests/CuppaClub.Tests.csproj) mencakup `BrewTrackerTests.cs`, `FriendsOrderServiceTests.cs`, `RewardsAndMenuTests.cs`, dan `SweetRewardsPolicyAndLedgerTests.cs`:

- **Perintah:** `dotnet test CuppaClub.Tests\CuppaClub.Tests.csproj --nologo --verbosity minimal`
- **Hasil Terakhir:** `Passed! - Failed: 0, Passed: 64, Skipped: 0, Total: 64, Duration: 93 ms`

---

## 10. Build & Release Packaging Evidence

Pemaketan rilis dilakukan langsung dari branch `main` yang sudah tersinkron (`8cc03d11e7996d9800a2ad8a83f55c83c67234a6`):

| Artefak / Pemeriksaan | Hasil Terverifikasi |
| :--- | :--- |
| `dotnet build CuppaClub\CuppaClub.vbproj -c Debug --nologo` | Succeeded (`0 Warning(s), 0 Error(s)`) |
| `dotnet build CuppaClub\CuppaClub.vbproj -c Release --nologo` | Succeeded (`0 Warning(s), 0 Error(s)`) |
| `dotnet publish CuppaClub\CuppaClub.vbproj -p:PublishProfile=FolderProfile --nologo` | Succeeded (self-contained `win-x64`) |
| Backup ZIP Rilis Sebelumnya | `C:\Users\fikri\CuppaClub-Backups\CuppaClub-win-x64-backup-20261129_192004.zip` |
| Lokasi Folder Release Aktif | `C:\projek_vispro_kel3_CuppaClub\Release\CuppaClub-win-x64` (`290` file, tanpa `.pdb`, `appsettings.json` ada & `RELEASE_CFG_SECRET=False`) |
| Smoke Test Eksekusi `CuppaClub.exe` | `SMOKE_TEST_ALIVE_3S=True` (berjalan stabil selama 3 detik sebelum dihentikan bersih) |
| Paket ZIP Release Final | `C:\projek_vispro_kel3_CuppaClub\Release\CuppaClub-win-x64.zip` |
| Ukuran Paket ZIP Release | `51,116,153` byte (`48.75 MB`) |
| SHA-256 Paket ZIP Release | `869BD5D2644638F40E5718126DF33A6581710256E925D323003B042B37222A70` |

---

## 11. GitHub PR & Branch Sync Evidence

- **Branch Kerja:** `feature/feature-completion-program` (`dd344fbf443922713f792a5b6067b1986d50566f`, `34 files changed`).
- **Pull Request `#11`:** Dibuat dan digabungkan ke `main` dengan merge commit `8cc03d11e7996d9800a2ad8a83f55c83c67234a6`.
- **Sinkronisasi Lokal:** `git checkout main` dan `git pull origin main` menghasilkan fast-forward bersih ke `8cc03d11e7996d9800a2ad8a83f55c83c67234a6`.

---

## 12. Live Production & Realtime Verification Status

| Aspek Live Production | Status | Penjelasan Faktual |
| :--- | :--- | :--- |
| Pembacaan read-only `public.menu_items` via publishable key | `PASS` | Berhasil mengambil 8 UUID item menu asli dari Production (semua `image_url` saat ini `''`). |
| Penerapan 2 migrasi SQL baru ke Production (`20261129180000`, `20261129181000`) | `BLOCKED` | Tidak tersedia `PGPASSWORD` atau `SUPABASE_ACCESS_TOKEN` dalam sesi untuk menjalankan migrasi dan backup `pg_dump` terbaru. |
| Upload 8 foto menu ke bucket Storage `menu-photos` & update `image_url` | `BLOCKED` | Kebijakan RLS `menu_photos_admin_write` dan `menu_items_admin_update` mewajibkan sesi Admin atau `service_role`. |
| Uji WebSocket Supabase Realtime live & uji penulisan 3 peran (Customer/Staff/Admin) | `BLOCKED` | Memerlukan akun uji aktif serta migrasi room-submit yang terlebih dahulu terpasang di Production. |

---

## 13. Honest PASS / WARN / FAIL / BLOCKED Matrix

| Kategori | Status | Ringkasan Bukti |
| :--- | :--- | :--- |
| Build Debug & Release (.NET 10 WinForms) | `PASS` | `0 Warning(s), 0 Error(s)` |
| Automated Unit Tests (`CuppaClub.Tests`) | `PASS` | `64/64 Passed` (`93 ms`) |
| Verifikasi SQL & Keamanan RLS pada PostgreSQL 18.6 Disposable | `PASS` | `SCHEMA_AND_ALL_MIGRATIONS_2X_OK=True`, `32/32` rollback PASS, parallel `redeem_reward` race PASS |
| Paket Aset 8 Foto Menu Asli (GDI+ `960x600`, Lisensi Terbuka) | `PASS` | Seluruh 8 file tervalidasi `Image.FromFile`, SHA-256 tercatat, inspeksi visual lulus |
| Windows Self-Contained Release (`win-x64`) & Smoke Test | `PASS` | `290` file, `SMOKE_TEST_ALIVE_3S=True`, `51,116,153` B, SHA-256 terhitung |
| GitHub Commit, PR `#11` Merge & Sync `main` | `PASS` | `dd344fb` -> PR `#11` -> `main` (`8cc03d1`) |
| Katalog Reward Production (`100/250/350`) | `WARN` | Masih berstatus proposal dasar; belum disetujui final sebagai data Production dan `RedeemBackendApproved = False` dipertahankan |
| Penerapan Migrasi, Upload Foto & Uji Realtime Production | `BLOCKED` | Menunggu kredensial DB / Supabase Admin / `service_role` milik pemilik proyek |

---

## 14. Security & Secret Hygiene Audit

- Pemindaian secret terhadap perubahan staged pada PR `#11` (`SECRET_VALUE_SCAN_CLEAN`) memastikan nol `sb_secret_`, JWT `service_role`, kunci privat, atau URI PostgreSQL berkredensial masuk ke Git.
- File konfigurasi lokal [`CuppaClub/appsettings.json`](../../CuppaClub/appsettings.json) dan `.env*` tetap diabaikan oleh [`.gitignore`](../../.gitignore).
- Di dalam paket rilis `CuppaClub-win-x64`, `appsettings.json` hanya memuat URL proyek dan *publishable anon key* (`RELEASE_CFG_SECRET=False`).
- Seluruh backup database/rilis eksisting di `C:\Users\fikri\CuppaClub-Backups\` tetap terjaga dan tidak ada yang dihapus.

---

## 15. Residual Risks & Limitations

1. **Perilaku Aplikasi terhadap Production Sebelum Migrasi:** Fitur RPC `submit_room_order` dan `confirm_order_payment_sim` serta `is_order_ready_for_staff` baru tersedia di migrasi lokal (`20261129180000`). Sebelum migrasi tersebut diterapkan ke Production, pemanggilan RPC terkait pada environment Production akan gagal hingga skema Production diperbarui.
2. **Sweet Rewards Live Redeem:** `RewardsService.RedeemBackendApproved` sengaja diset `False` sampai migrasi `20261129181000` terpasang di Production dan daftar hadiah Production disetujui.
3. **Foto Menu Production:** Kolom `image_url` untuk seluruh 8 item menu di Production saat ini masih kosong (`''`), sehingga galeri menu menampilkan placeholder hingga Admin mengunggah 8 aset dari `assets/menu-photos/`.

---

## 16. Owner Action Checklist to Unblock Production

Untuk menuntaskan status `BLOCKED` menuju kesiapan demo Production penuh, pemilik proyek perlu melakukan langkah berikut secara berurutan:

1. **Backup Database Production Sebelum Migrasi** menggunakan `pg_dump` dengan kredensial PostgreSQL yang sah.
2. **Terapkan 2 Migrasi Lokal ke Production (`mxvgmqninjinwqnvpdhq`):**
   - `supabase/migrations/20261129180000_harden_orders_rooms_and_payment_rpc.sql`
   - `supabase/migrations/20261129181000_sweet_rewards_earn_redeem_reversal.sql`
3. **Unggah 8 Foto Menu ke Bucket `menu-photos`:**
   - Buka aplikasi CuppaClub sebagai **Admin** -> modul Manajemen Menu (`MenuItemEditorForm`), atau jalankan skrip unggah admin terotorisasi menggunakan 8 file pada `assets/menu-photos/` sesuai tabel UUID di Bagian 7 laporan ini.
4. **Putuskan & Aktifkan Katalog Sweet Rewards (Opsional sesuai kebijakan bisnis):**
   - Jika katalog `100/250/350` poin telah disetujui, isi data reward Production dan ubah `RewardsService.RedeemBackendApproved = True` lalu terbitkan ulang build rilis.
5. **Jalankan Smoke Test End-to-End 3 Peran pada Production:**
   - Login sebagai Customer A & B (buat room -> tambah item -> kunci -> host klik `Kirim Pesanan`), login sebagai Staff (verifikasi antrean baru muncul setelah `submitted`, jalankan `Konfirmasi Bayar (Sim)` dan transisi `Waiting -> Preparing -> Ready -> Completed`), serta cek pembaruan Realtime.

---

## 17. Final Verdict

**Verdict: `BLOCKED`**

Seluruh target perangkat lunak lokal, keamanan migrasi SQL + uji beban/balap PostgreSQL 18.6 disposable, paket aset foto menu nyata, 64/64 unit test, dokumentasi `README.md`, sinkronisasi PR `#11` ke `main`, dan build rilis self-contained `CuppaClub-win-x64.zip` telah selesai dengan status `PASS`. Namun karena langkah wajib ke lingkungan Production (penerapan migrasi ke `mxvgmqninjinwqnvpdhq`, unggah 8 foto ke Storage bucket `menu-photos`, verifikasi Realtime live, serta persetujuan akhir katalog reward) secara sah terhalang ketiadaan kredensial Admin/DB/service_role di lingkungan eksekusi ini, status final proyek ditetapkan secara jujur sebagai **`BLOCKED`** hingga Owner menyelesaikan daftar tindakan pada Bagian 16.
