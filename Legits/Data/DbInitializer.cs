using Legits.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Legits.Models;

namespace Legits.Data;

public static class DbInitializer
{
    public const string DemoPassword = "Legits123";

    public static async Task InitializeAsync(IServiceProvider services, IConfiguration config, ILogger logger)
    {
        using var scope = services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();

        if (config.GetValue("Database:MigrateOnStartup", true))
        {
            logger.LogInformation("Menjalankan migrasi database...");
            await db.Database.MigrateAsync();
        }

        if (config.GetValue("Database:SeedDemo", true) && !await db.Users.AnyAsync())
        {
            logger.LogInformation("Mengisi data demo...");
            var users = scope.ServiceProvider.GetRequiredService<UserManager<AppUser>>();
            var clock = scope.ServiceProvider.GetRequiredService<TimeProvider>();
            await SeedAsync(db, users, clock.GetUtcNow().UtcDateTime);
        }
    }

    /// <summary>
    /// Menggeser jam ambil data demo ke siang atau sore (mulai 11.00 sampai 17.00 WIB), kapan pun data dibuat.
    /// Riwayat hanya digeser mundur. PO berjalan yang masih sempat diambil hari ini tetap di hari ini.
    /// </summary>
    public static DateTime DaytimePickup(DateTime utc, bool past, DateTime now)
    {
        var wib = Wib.ToWib(utc);
        var time = wib.TimeOfDay;
        if (time >= TimeSpan.FromHours(11) && time <= TimeSpan.FromHours(17)) return utc;
        var last = wib.Date.AddHours(17);
        if (!past && wib > last && Wib.ToWib(now).AddHours(1.5) <= last) return Wib.ToUtc(last);
        var spread = TimeSpan.FromMinutes(30 * (wib.Hour % 5));
        var day = past
            ? (time > TimeSpan.FromHours(17) ? wib.Date : wib.Date.AddDays(-1))
            : (time < TimeSpan.FromHours(11) ? wib.Date : wib.Date.AddDays(1));
        return Wib.ToUtc(day + TimeSpan.FromHours(past ? 13 : 11) + spread);
    }

    public static async Task SeedAsync(AppDbContext db, UserManager<AppUser> users, DateTime now)
    {
        // Jam PO dibulatkan ke 30 menit berikutnya supaya data demo terlihat wajar (12.00, bukan 11.56).
        var anchor = new DateTime(now.Year, now.Month, now.Day, now.Hour, now.Minute >= 30 ? 30 : 0, 0, DateTimeKind.Utc).AddMinutes(30);
        async Task<AppUser> User(string email, string name, string? shop, string wa, string major, string? bio, int daysAgo)
        {
            var u = new AppUser
            {
                UserName = email, Email = email, EmailConfirmed = true,
                FullName = name, ShopName = shop, WhatsApp = wa, Major = major, Bio = bio,
                CreatedAt = now.AddDays(-daysAgo)
            };
            // Akun demo sengaja memakai password pendek yang mudah diketik saat presentasi,
            // jadi hash-nya dipasang langsung tanpa lewat aturan password pendaftar.
            u.PasswordHash = users.PasswordHasher.HashPassword(u, DemoPassword);
            var result = await users.CreateAsync(u);
            if (!result.Succeeded)
                throw new InvalidOperationException(string.Join("; ", result.Errors.Select(e => e.Description)));
            return u;
        }

        var sari = await User("sari@legits.test", "Sari Rahmawati", "Dapur Sari", "6281234567801", "Teknik Informatika",
            "Masak tiap pagi sebelum kelas. Risol mayo andalan sejak semester 2.", 60);
        var bima = await User("bima@legits.test", "Bima Pratama", "Kopi Kos Bima", "6281234567802", "Sistem Informasi",
            "Seduh manual di kos, gula aren asli dari Garut.", 40);
        var nadia = await User("nadia@legits.test", "Nadia Putri", null, "6281234567803", "Desain Komunikasi Visual", null, 30);
        var raka = await User("raka@legits.test", "Raka Aditya", null, "6281234567804", "Teknik Elektro", null, 25);
        var laras = await User("laras@legits.test", "Laras Wening", "Manis Laras", "6281234567805", "Manajemen Bisnis",
            "Kue rumahan, resep nenek, dipanggang malam sebelumnya.", 6);

        // Penjual demo dianggap sudah terverifikasi. Nadia dan Raka belum, supaya alurnya bisa dicoba.
        (sari.ItsEmail, bima.ItsEmail, laras.ItsEmail) = ("sari.demo@student.its.ac.id", "bima.demo@student.its.ac.id", "laras.demo@student.its.ac.id");

        Product P(AppUser s, string name, string desc, int price, Category c, int daysAgo) => new()
        {
            Seller = s, Name = name, Description = desc, Price = price, Category = c,
            CreatedAt = now.AddDays(-daysAgo), UpdatedAt = now.AddDays(-daysAgo)
        };

        var risol = P(sari, "Risol Mayo Smoked Beef", "Kulit renyah, isi smoked beef, telur rebus, dan mayo creamy. Digoreng pagi hari, masih anget waktu diambil.", 5000, Category.Camilan, 55);
        var dimsum = P(sari, "Dimsum Ayam (isi 4)", "Siomay ayam udang dengan saus chili oil buatan sendiri. Cocok buat ganjal sebelum praktikum.", 12000, Category.Camilan, 50);
        var nasiBakar = P(sari, "Nasi Bakar Cakalang", "Nasi gurih dibungkus daun pisang, isi suwiran cakalang pedas kemangi. Porsi kenyang.", 15000, Category.MakananBerat, 45);
        var kopi = P(bima, "Es Kopi Susu Gula Aren", "Espresso robusta-arabika, susu segar, dan gula aren cair. 250 ml, es dipisah biar nggak encer.", 13000, Category.Minuman, 38);
        var matcha = P(bima, "Iced Matcha Latte", "Matcha Jepang grade latte dengan susu oat. Manisnya bisa request lewat catatan.", 15000, Category.Minuman, 30);
        var brownies = P(laras, "Brownies Panggang Sekat", "Fudgy di tengah, crust tipis di atas. Satu kotak isi 4 potong dengan topping almond.", 8000, Category.Dessert, 5);
        var pisang = P(laras, "Banana Bread Slice", "Pisang ambon matang, kayu manis, dan walnut. Lembap dan tidak terlalu manis.", 9000, Category.Dessert, 4);
        var ayam = P(sari, "Ayam Goreng Lalapan", "Ayam ungkep bumbu kuning, digoreng garing, lengkap dengan sambal dan lalapan.", 18000, Category.MakananBerat, 34);
        var mie = P(sari, "Mie Ayam Pangsit", "Mie kenyal, ayam kecap, sawi, dan pangsit goreng. Kuah dibungkus terpisah.", 14000, Category.MakananBerat, 26);
        var lumpia = P(sari, "Lumpia Sayur (isi 3)", "Kulit tipis renyah, isi wortel, rebung, dan telur. Dapat saus sambal.", 10000, Category.Camilan, 20);
        var cendol = P(bima, "Es Cendol Gula Aren", "Cendol pandan, santan segar, dan gula aren cair. Es dipisah.", 8000, Category.Minuman, 24);
        var esteh = P(bima, "Es Teh Manis", "Teh tubruk wangi melati, manisnya pas. Gelas besar 400 ml.", 4000, Category.Minuman, 18);
        var lapis = P(laras, "Kue Lapis Legit", "Dipanggang selapis demi selapis dengan mentega dan rempah. Harga per potong.", 10000, Category.Dessert, 3);
        var puding = P(laras, "Puding Pandan Kelapa", "Puding pandan lembut dengan lapisan santan. Dijual per potong, enak dingin.", 7000, Category.Dessert, 2);
        // Foto demo ikut disalin ke folder output. Kalau filenya tidak ada, menu tampil tanpa foto.
        void Photo(Product p, string file)
        {
            var path = Path.Combine(AppContext.BaseDirectory, "Data", "SeedImages", file);
            if (!File.Exists(path)) return;
            p.Image = new StoredImage { Id = Guid.NewGuid(), Data = File.ReadAllBytes(path), ContentType = "image/webp", CreatedAt = p.CreatedAt };
        }
        Photo(risol, "risol.webp");
        Photo(dimsum, "dimsum.webp");
        Photo(nasiBakar, "nasi.webp");
        Photo(kopi, "kopi.webp");
        Photo(matcha, "matcha.webp");
        Photo(brownies, "brownies.webp");
        Photo(pisang, "banana.webp");
        Photo(ayam, "ayam.webp");
        Photo(mie, "bakso.webp");
        Photo(lumpia, "lumpia.webp");
        Photo(cendol, "cendol.webp");
        Photo(esteh, "esteh.webp");
        Photo(lapis, "kuelapis.webp");
        Photo(puding, "puding.webp");
        db.Products.AddRange(risol, dimsum, nasiBakar, kopi, matcha, brownies, pisang, ayam, mie, lumpia, cendol, esteh, lapis, puding);

        db.PickupPoints.AddRange(
            new PickupPoint { Seller = sari, Name = "Lobby Gedung Teknik Informatika", Notes = "Dekat tangga, sebelah mading HMTC", CreatedAt = now.AddDays(-50) },
            new PickupPoint { Seller = sari, Name = "Kantin Pusat ITS", CreatedAt = now.AddDays(-50) },
            new PickupPoint { Seller = bima, Name = "Depan Perpustakaan Pusat ITS", Notes = "Cari yang pakai jaket hijau", CreatedAt = now.AddDays(-35) },
            new PickupPoint { Seller = laras, Name = "Taman Alumni ITS", CreatedAt = now.AddDays(-5) });

        Batch B(Product p, int quota, double closeInHours, double pickupDelayHours, string location, string? note = null)
        {
            var close = anchor.AddHours(closeInHours);
            var pickup = DaytimePickup(close.AddHours(pickupDelayHours), past: closeInHours < 0, now);
            if (close >= pickup) close = pickup.AddHours(-pickupDelayHours);
            return new()
            {
                Product = p, Quota = quota,
                OrderCloseAt = close, PickupStartAt = pickup, PickupEndAt = pickup.AddHours(1.5),
                PickupLocation = location, Note = note,
                CreatedAt = now.AddHours(Math.Min(closeInHours, 0) - 24)
            };
        }

        // PO yang sedang berjalan
        var risolNow = B(risol, 40, 3, 1, "Lobby Gedung Teknik Informatika", "Bisa titip saus sambal, tulis di catatan.");
        var dimsumNow = B(dimsum, 25, 20, 2, "Kantin Pusat ITS");
        var nasiNow = B(nasiBakar, 10, 5, 1, "Lobby Gedung Teknik Informatika");
        var kopiNow = B(kopi, 30, 0.75, 0.5, "Depan Perpustakaan Pusat ITS", "Es dipisah, bawa tumbler sendiri dapat potongan Rp1.000.");
        var matchaNow = B(matcha, 20, 4, 0.5, "Depan Perpustakaan Pusat ITS");
        var browniesNow = B(brownies, 20, 40, 2, "Taman Alumni ITS");
        var pisangNow = B(pisang, 15, 22, 2, "Taman Alumni ITS");
        db.Batches.AddRange(
            B(ayam, 20, 46, 3, "Kantin Pusat ITS"),
            B(mie, 25, 50, 3, "Lobby Gedung Teknik Informatika"),
            B(lumpia, 30, 28, 2, "Kantin Pusat ITS"),
            B(cendol, 20, 26, 1, "Depan Perpustakaan Pusat ITS"),
            B(esteh, 40, 44, 1, "Depan Perpustakaan Pusat ITS"),
            B(lapis, 16, 52, 2, "Taman Alumni ITS"),
            B(puding, 18, 30, 2, "Taman Alumni ITS"));
        // PO yang sudah lewat (riwayat + ulasan)
        var risolPast = B(risol, 40, -50, 1, "Lobby Gedung Teknik Informatika");
        var kopiPast = B(kopi, 25, -30, 0.5, "Depan Perpustakaan Pusat ITS");
        var matchaPast = B(matcha, 20, -20, 0.5, "Depan Perpustakaan Pusat ITS");
        var nasiPast = B(nasiBakar, 12, -75, 1, "Kantin Pusat ITS");
        db.Batches.AddRange(risolNow, dimsumNow, nasiNow, kopiNow, matchaNow, browniesNow, pisangNow, risolPast, kopiPast, matchaPast, nasiPast);

        void O(Batch b, AppUser buyer, int qty, OrderStatus status,             string? note = null, int? rating = null, string? comment = null, string? reply = null)
        {
            var created = b.OrderCloseAt.AddHours(-Random.Shared.Next(2, 10));
            if (created > now) created = now.AddMinutes(-Random.Shared.Next(5, 90));
            var order = new Order
            {
                PickupCode = Order.NewPickupCode(db.Orders.Local.Where(x => x.Batch == b).Select(x => x.PickupCode).ToHashSet()),
                Batch = b, Buyer = buyer, Quantity = qty, UnitPrice = b.Product.Price, Note = note,
                Status = status,
                IsPaid = status == OrderStatus.Completed,
                CancelledBy = status == OrderStatus.Cancelled ? CancelledBy.Buyer : null,
                CreatedAt = created, UpdatedAt = created
            };
            if (status != OrderStatus.Cancelled) b.Reserved += qty;
            if (rating is not null)
                order.Review = new Review { Rating = rating.Value, Comment = comment, CreatedAt = b.PickupEndAt.AddHours(2), UpdatedAt = b.PickupEndAt.AddHours(2),
                    Reply = reply, RepliedAt = reply is null ? null : b.PickupEndAt.AddHours(5) };
            db.Orders.Add(order);
        }

        O(risolNow, nadia, 3, OrderStatus.Pending, note: "Sausnya dipisah ya kak");
        O(risolNow, raka, 5, OrderStatus.Confirmed);
        O(risolNow, bima, 2, OrderStatus.Pending);
        O(dimsumNow, raka, 2, OrderStatus.Pending);
        O(nasiNow, nadia, 2, OrderStatus.Confirmed);
        O(nasiNow, raka, 4, OrderStatus.Confirmed);
        O(nasiNow, laras, 3, OrderStatus.Pending);
        O(nasiNow, bima, 1, OrderStatus.Pending);
        O(kopiNow, nadia, 1, OrderStatus.Confirmed, "Less sugar");
        O(kopiNow, sari, 2, OrderStatus.Pending);
        O(matchaNow, sari, 2, OrderStatus.Pending);
        O(browniesNow, raka, 1, OrderStatus.Pending);
        O(browniesNow, nadia, 2, OrderStatus.Cancelled);

        O(risolPast, nadia, 4, OrderStatus.Completed, rating: 5, comment: "Masih anget pas diambil, mayonya lumer. Langganan!", reply: "Makasih Nadia! Besok-besok aku siapin saus ekstra.");
        O(risolPast, raka, 10, OrderStatus.Completed, "Buat rapat himpunan", 5, "Pesan 10 buat rapat, semuanya habis dalam 5 menit.");
        O(risolPast, bima, 3, OrderStatus.Completed, rating: 4, comment: "Enak, cuma kemarin agak telat 10 menit.", reply: "Maaf ya, kemarin kelasku mundur. Minggu ini aku datang lebih awal.");
        O(risolPast, laras, 23, OrderStatus.Completed);
        O(nasiPast, nadia, 1, OrderStatus.Completed, rating: 5, comment: "Pedasnya pas, porsinya beneran kenyang.");
        O(nasiPast, raka, 11, OrderStatus.Completed);
        O(kopiPast, nadia, 2, OrderStatus.Completed, rating: 5, comment: "Gula arennya berasa, nggak bikin eneg.");
        O(kopiPast, raka, 1, OrderStatus.Completed, rating: 4, comment: "Enak! Esnya dipisah jadi nggak encer.");
        O(kopiPast, sari, 3, OrderStatus.Cancelled);
        O(matchaPast, nadia, 1, OrderStatus.Completed, "Less sugar", 4, "Matchanya kerasa, oat milk-nya cocok.");
        O(matchaPast, laras, 2, OrderStatus.Completed, rating: 5, comment: "Seger banget buat kelas siang.");

        db.Follows.AddRange(
            new Follow { Follower = raka, Seller = sari, CreatedAt = now.AddDays(-20) },
            new Follow { Follower = raka, Seller = laras, CreatedAt = now.AddDays(-3) },
            new Follow { Follower = nadia, Seller = sari, CreatedAt = now.AddDays(-18) },
            new Follow { Follower = nadia, Seller = bima, CreatedAt = now.AddDays(-12) });
        db.Favorites.AddRange(
            new Favorite { User = raka, Product = kopi, CreatedAt = now.AddDays(-9) },
            new Favorite { User = raka, Product = risol, CreatedAt = now.AddDays(-8) },
            new Favorite { User = nadia, Product = risol, CreatedAt = now.AddDays(-15) },
            new Favorite { User = nadia, Product = matcha, CreatedAt = now.AddDays(-2) });
        await db.SaveChangesAsync();

        // Notifikasi dibuat setelah pesanan punya nomor.
        void N(AppUser to, string title, string text, string url, double hoursAgo, bool read = false) =>
            db.Notifications.Add(new Notification { User = to, Title = title, Text = text, Url = url, CreatedAt = now.AddHours(-hoursAgo), IsRead = read });
        Order Of(Batch b, AppUser buyer) => db.Orders.Local.First(o => o.Batch == b && o.Buyer == buyer);

        N(raka, "Pesananmu dikonfirmasi", "4× Nasi Bakar Cakalang. Ambil sesuai jadwal PO.", $"/pesanan/{Of(nasiNow, raka).Id}", 0.3);
        N(raka, "Menu favoritmu, Es Kopi Susu Gula Aren, buka PO", $"Pesan sebelum {Services.Wib.Short(kopiNow.OrderCloseAt)}. Kuota 30 porsi.", $"/menu/{kopi.Id}", 5);
        N(raka, "Manis Laras buka PO Brownies Panggang Sekat", $"Pesan sebelum {Services.Wib.Short(browniesNow.OrderCloseAt)}. Kuota 20 porsi.", $"/menu/{brownies.Id}", 24, read: true);
        N(nadia, "Dapur Sari membalas ulasanmu", "Makasih Nadia! Besok-besok aku siapin saus ekstra.", $"/pesanan/{Of(risolPast, nadia).Id}", 40);
        N(sari, "Pesanan baru dari Nadia", "3× Risol Mayo Smoked Beef, total Rp15.000.", $"/dapur/po/{risolNow.Id}#o-{Of(risolNow, nadia).Id}", 0.5);
        N(sari, "Pesanan baru dari Raka", "2× Dimsum Ayam (isi 4), total Rp24.000.", $"/dapur/po/{dimsumNow.Id}#o-{Of(dimsumNow, raka).Id}", 1);
        N(sari, "Nadia memberi 5 bintang", "Pedasnya pas, porsinya beneran kenyang.", $"/dapur/ulasan#ulasan-{Of(nasiPast, nadia).Id}", 70, read: true);
        N(bima, "Pesanan baru dari Sari", "2× Es Kopi Susu Gula Aren, total Rp26.000.", $"/dapur/po/{kopiNow.Id}#o-{Of(kopiNow, sari).Id}", 0.6);
        await db.SaveChangesAsync();
        await SeedReviewsAsync(db, now);
    }

    /// <summary>
    /// Riwayat beli dan ulasan bintang 1 sampai 5 untuk menu demo yang belum punya rating.
    /// Aman dijalankan ulang: menu yang sudah punya ulasan dilewati.
    /// </summary>
    public static async Task SeedReviewsAsync(AppDbContext db, DateTime now)
    {
        const string nadia = "nadia@legits.test", raka = "raka@legits.test", sari = "sari@legits.test",
            bima = "bima@legits.test", laras = "laras@legits.test";
        var menus = new (string Menu, (string Buyer, int Qty, int Rating, string Comment)[] Reviews)[]
        {
            ("Banana Bread Slice", [(nadia, 2, 5, "Lembap dan wangi kayu manis."), (raka, 1, 4, "Enak, potongannya pas."), (sari, 3, 5, "Cocok buat teman begadang.")]),
            ("Dimsum Ayam (isi 4)", [(nadia, 1, 4, "Chili oilnya mantap."), (bima, 2, 4, "Isinya padat."), (laras, 1, 5, "Masih hangat waktu diambil.")]),
            ("Brownies Panggang Sekat", [(raka, 2, 5, "Fudgy, nggak kemanisan."), (nadia, 1, 5, "Crust atasnya juara."), (bima, 1, 4, "Enak, andai potongannya lebih besar.")]),
            ("Ayam Goreng Lalapan", [(raka, 2, 5, "Sambalnya pedas segar."), (nadia, 1, 4, "Ayamnya empuk, porsinya kenyang.")]),
            ("Mie Ayam Pangsit", [(bima, 1, 4, "Pangsitnya renyah."), (raka, 1, 3, "Rasanya oke, kuahnya kurang banyak."), (nadia, 2, 4, "Mienya kenyal.")]),
            ("Lumpia Sayur (isi 3)", [(laras, 2, 3, "Biasa saja, isinya agak sedikit."), (raka, 1, 2, "Sudah dingin dan kulitnya lembek."), (nadia, 1, 4, "Cabai rawitnya pas.")]),
            ("Es Cendol Gula Aren", [(nadia, 2, 5, "Gula arennya wangi."), (sari, 1, 5, "Segar banget siang-siang.")]),
            ("Es Teh Manis", [(raka, 1, 2, "Kemanisan."), (nadia, 1, 1, "Tumpah di jalan, tutupnya kurang rapat."), (laras, 2, 3, "Standar.")]),
            ("Kue Lapis Legit", [(sari, 1, 5, "Lapisannya rapi, rempahnya terasa."), (nadia, 2, 5, "Mahal sedikit tapi sepadan."), (raka, 1, 5, "Legit beneran.")]),
            ("Puding Pandan Kelapa", [(bima, 1, 1, "Santannya sudah asam."), (raka, 1, 2, "Terlalu lembek.")]),
        };

        var users = await db.Users.ToDictionaryAsync(u => u.Email!);
        var day = 2;
        foreach (var (name, reviews) in menus)
        {
            var product = await db.Products.FirstOrDefaultAsync(p => p.Name == name);
            if (product is null || await db.Orders.AnyAsync(o => o.Batch.ProductId == product.Id && o.Review != null)) continue;
            var location = await db.Batches.Where(b => b.ProductId == product.Id).Select(b => b.PickupLocation).FirstOrDefaultAsync();
            if (location is null) continue;

            var pickup = Wib.ToUtc(Wib.ToWib(now).Date.AddDays(-day++).AddHours(12));
            var batch = new Batch
            {
                Product = product, Quota = 20, OrderCloseAt = pickup.AddHours(-2),
                PickupStartAt = pickup, PickupEndAt = pickup.AddHours(1.5),
                PickupLocation = location, CreatedAt = pickup.AddHours(-24)
            };
            var codes = new HashSet<int>();
            foreach (var r in reviews)
            {
                var code = Order.NewPickupCode(codes);
                codes.Add(code);
                var ordered = batch.OrderCloseAt.AddHours(-3);
                var reviewed = batch.PickupEndAt.AddHours(2);
                db.Orders.Add(new Order
                {
                    PickupCode = code, Batch = batch, Buyer = users[r.Buyer], Quantity = r.Qty, UnitPrice = product.Price,
                    Status = OrderStatus.Completed, IsPaid = true,
                    CreatedAt = ordered, UpdatedAt = ordered,
                    Review = new Review { Rating = r.Rating, Comment = r.Comment, CreatedAt = reviewed, UpdatedAt = reviewed }
                });
                batch.Reserved += r.Qty;
            }
        }
        await db.SaveChangesAsync();
    }
}
