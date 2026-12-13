# Legits

Aplikasi pre-order (PO) makanan antarmahasiswa ITS. Penjual membuka PO dengan kuota dan jam tutup, pembeli memesan, lalu mengambil dan membayar tunai di titik ambil kampus.

## Fitur

- Daftar, masuk, keluar, lupa password, ubah profil, dan hapus akun
- Kelola menu, PO, dan titik ambil (tambah, lihat, ubah, hapus)
- Pesan dengan kuota yang tidak bisa terlampaui, maksimal 10 porsi per orang per PO
- Kode ambil: pesanan baru bisa diselesaikan kalau penjual memasukkan kode milik pembeli
- Jual hanya untuk akun yang diverifikasi lewat email ITS
- Ulasan dan balasan, favorit, ikuti toko, notifikasi

## Teknologi

ASP.NET Core MVC (.NET 10), Entity Framework Core, SQL Server, ASP.NET Core Identity, xUnit.

## Menjalankan di komputer sendiri

Butuh .NET 10 SDK dan SQL Server LocalDB. Jalankan `run.bat`, atau:

```
dotnet run --project Legits/Legits.csproj --launch-profile http
```

Buka http://localhost:5204. Database dan data contoh dibuat otomatis saat pertama kali.

Akun contoh (password `Legits123`):

| Email | Peran |
|---|---|
| sari@legits.test | Penjual |
| bima@legits.test | Penjual |
| laras@legits.test | Penjual |
| nadia@legits.test | Pembeli |
| raka@legits.test | Pembeli |

Selama `Database__SeedDemo` aktif, menu contoh yang PO-nya sudah tutup dibuka lagi secara otomatis.

Di mode pengembangan, tautan verifikasi ITS dan reset password tampil langsung di halaman karena email tidak dikirim.

## Tes

```
dotnet test Legits.Tests
```

## Deploy

Atur di server (contoh: Azure App Service, pengaturan aplikasi):

| Nama | Isi |
|---|---|
| `ConnectionStrings__DefaultConnection` | Connection string Azure SQL |
| `Database__SeedDemo` | `true` untuk situs demo (akun contoh dan PO otomatis), `false` untuk pemakaian sungguhan |
| `App__BaseUrl` | Alamat situs |
| `Email__Host`, `Email__Port`, `Email__User`, `Email__Password`, `Email__From` | Akun SMTP pengirim email |

Tanpa pengaturan email, verifikasi ITS dan reset password ditolak di server.
