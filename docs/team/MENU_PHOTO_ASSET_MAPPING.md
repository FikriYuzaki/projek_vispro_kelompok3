# Pemetaan Aset Foto Café Menu Gallery CuppaClub

Dokumen ini menetapkan spesifikasi dan pemetaan delapan aset foto menu untuk bucket Storage `menu-photos`. **Belum ada foto yang diunggah ke Production.** Seluruh unggahan ke `menu_items.image_url` menunggu persetujuan dan penyediaan aset resmi dari pemilik proyek.

## Spesifikasi Teknis Wajib (Kompatibel WinForms GDI+)

| Parameter | Ketentuan | Catatan Implementasi |
|---|---|---|
| Format File | **JPG / JPEG** (atau PNG) | Decoder UI (`System.Drawing.Image.FromStream`) berbasis GDI+ belum mendukung WebP. `MenuService.IsAllowedPhotoExtension` dan `MenuItemEditorForm` menolak `.webp`. |
| Orientasi & Rasio | **Landscape `16:10`** atau **`3:2`** | Selaras dengan area kartu `228x134` (`aspect-fill`) dan panel detail `296x182` di `MenuGalleryControl`. |
| Resolusi Disarankan | `960x600` (16:10) atau `1200x800` (3:2) | Cukup tajam tanpa membebani bandwidth dekstop. |
| Target Ukuran File | `150 KB - 500 KB` per file | Mengurangi waktu unduh saat galeri memuat 8 kartu bersamaan. |
| Batas Maksimum Upload | `2 MB` (`2.097.152` byte) | Divalidasi oleh `MenuService.UploadMenuPhotoAsync`. |
| Bucket & Path | Bucket `menu-photos`, prefix `menu/` | Hak tulis/hapus khusus `admin` (`menu_photos_admin_write`); baca publik (`menu_photos_public_read`). |

## Tabel Pemetaan Delapan Menu

| No | Nama Menu (`menu_items.name`) | Kategori | Nama File Target | Path Bucket (`menu-photos`) | Kondisi `image_url` Saat Ini | Arahan Visual Produk |
|---|---|---|---|---|---|---|
| 1 | `Caramel Oat Latte` | Coffee | `caramel-oat-latte.jpg` | `menu/caramel-oat-latte.jpg` | Kosong (`""`) | Gelas latte hangat/dingin bertekstur susu oat krem dengan siraman karamel cokelat keemasan, pencahayaan alami kafe hangat. |
| 2 | `Iced Aren Brown Sugar Latte` | Coffee | `iced-aren-brown-sugar-latte.jpg` | `menu/iced-aren-brown-sugar-latte.jpg` | Kosong (`""`) | Gelas tinggi bening berisi es batu, gradasi gula aren cokelat tua di dasar, susu, dan espresso di atas meja kayu kafe. |
| 3 | `Basque Burnt Cheesecake` | Dessert | `basque-burnt-cheesecake.jpg` | `menu/basque-burnt-cheesecake.jpg` | Kosong (`""`) | Sepotong cheesecake karamel gelap di permukaan atas dengan bagian tengah lembut krem, disajikan di piring keramik krem minimalis. |
| 4 | `Classic Tiramisu Cup` | Dessert | `classic-tiramisu-cup.jpg` | `menu/classic-tiramisu-cup.jpg` | Kosong (`""`) | Tiramisu berlapis krim mascarpone dan ladyfinger dalam gelas dessert bening dengan taburan bubuk kakao merata di permukaan. |
| 5 | `Belgian Dark Choco` | Non-Coffee | `belgian-dark-choco.jpg` | `menu/belgian-dark-choco.jpg` | Kosong (`""`) | Minuman cokelat pekat Belgian di cangkir atau gelas bening dengan serutan dark chocolate di atas busa susu halus. |
| 6 | `Strawberry Cream Matcha` | Non-Coffee | `strawberry-cream-matcha.jpg` | `menu/strawberry-cream-matcha.jpg` | Kosong (`""`) | Layer jelas stroberi merah di bawah, susu putih di tengah, dan matcha hijau cerah di atas dalam gelas bening. |
| 7 | `Cinnamon Sugar Brioche` | Pastry | `cinnamon-sugar-brioche.jpg` | `menu/cinnamon-sugar-brioche.jpg` | Kosong (`""`) | Roti brioche panggang keemasan berbentuk ulir/loaf dengan taburan gula kayu manis di atas piring saji hangat. |
| 8 | `Honey Butter Croissant` | Pastry | `honey-butter-croissant.jpg` | `menu/honey-butter-croissant.jpg` | Kosong (`""`) | Croissant berlapis renyah berkilau madu mentega berwarna keemasan di atas piring atau talenan kayu ringan. |

## Prosedur Upload Setelah Aset Resmi Disetujui

1. Login ke CuppaClub desktop menggunakan akun ber-role `admin`.
2. Buka tab **Café Menu Gallery**, pilih masing-masing menu, lalu klik ubah item (`MenuItemEditorForm`).
3. Unggah file `.jpg` terverifikasi sesuai tabel di atas (`<= 2 MB`), periksa URL bucket `menu-photos`, lalu simpan.
4. Uji tampilannya pada kartu katalog dan panel detail, lalu catat hasilnya di [E2E_VERIFICATION_CHECKLIST.md](E2E_VERIFICATION_CHECKLIST.md).
