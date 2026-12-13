using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Legits.Data;
using Legits.Infrastructure;
using Legits.Models;
using Legits.Services;

namespace Legits.Tests;

public sealed class FakeClock(DateTime utcNow) : TimeProvider
{
    public DateTime UtcNow { get; set; } = utcNow;
    public override DateTimeOffset GetUtcNow() => new(UtcNow, TimeSpan.Zero);
}

public sealed class ServiceTests : IDisposable
{
    private readonly SqliteConnection _conn = new("DataSource=:memory:");
    private readonly FakeClock _clock = new(new DateTime(2026, 12, 14, 3, 0, 0, DateTimeKind.Utc));
    private readonly AppDbContext _db;

    public ServiceTests()
    {
        _conn.Open();
        _db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options);
        _db.Database.EnsureCreated();
    }

    public void Dispose()
    {
        _db.Dispose();
        _conn.Dispose();
    }

    private DateTime Now => _clock.UtcNow;
    private OrderService Orders => new(_db, _clock);
    private BatchService Batches => new(_db, _clock);

    private AppUser AddUser(string id)
    {
        var u = new AppUser { Id = id, UserName = id, Email = $"{id}@t.test", FullName = id, CreatedAt = Now };
        _db.Users.Add(u);
        return u;
    }

    /// <summary>Penjual "seller" dengan satu produk Rp5.000 dan satu PO berkuota <paramref name="quota"/>.</summary>
    private async Task<Batch> SeedBatch(int quota = 10)
    {
        var seller = AddUser("seller");
        AddUser("buyer");
        AddUser("buyer2");
        var product = new Product { Seller = seller, Name = "Risol", Description = "Risol mayo enak", Price = 5000, CreatedAt = Now, UpdatedAt = Now };
        var batch = new Batch
        {
            Product = product, Quota = quota, OrderCloseAt = Now.AddHours(3),
            PickupStartAt = Now.AddHours(4), PickupEndAt = Now.AddHours(5), PickupLocation = "Gedung B", CreatedAt = Now
        };
        _db.Batches.Add(batch);
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();
        return batch;
    }

    private async Task<Batch> Reload(int id) => await _db.Batches.AsNoTracking().FirstAsync(b => b.Id == id);

    [Fact]
    public async Task Place_reserves_quota_and_snapshots_price()
    {
        var b = await SeedBatch(10);
        var r = await Orders.PlaceAsync(b.Id, "buyer", 3, " sambal ");

        Assert.True(r.Ok, r.Error);
        Assert.Equal(3, (await Reload(b.Id)).Reserved);
        var order = await _db.Orders.AsNoTracking().SingleAsync();
        Assert.Equal(5000, order.UnitPrice);
        Assert.Equal("sambal", order.Note);
        Assert.Equal(OrderStatus.Pending, order.Status);
    }

    [Fact]
    public async Task Place_gives_each_order_its_own_pickup_code()
    {
        var b = await SeedBatch(10);
        Assert.True((await Orders.PlaceAsync(b.Id, "buyer", 1, null)).Ok);
        Assert.True((await Orders.PlaceAsync(b.Id, "buyer2", 1, null)).Ok);

        var codes = await _db.Orders.AsNoTracking().Select(o => o.PickupCode).ToListAsync();

        Assert.All(codes, c => Assert.InRange(c, 1000, 9999));
        Assert.Equal(2, codes.Distinct().Count());
    }

    [Fact]
    public void New_pickup_code_skips_taken_codes()
    {
        var taken = Enumerable.Range(1000, 9000).Where(c => c != 4821).ToHashSet();

        Assert.Equal(4821, Order.NewPickupCode(taken));
    }

    [Fact]
    public async Task Ready_notification_tells_the_buyer_the_pickup_code()
    {
        var b = await SeedBatch();
        var id = (await Orders.PlaceAsync(b.Id, "buyer", 1, null)).Id!.Value;

        Assert.True((await Orders.SetStatusBySellerAsync(id, "seller", OrderStatus.Ready)).Ok);

        var code = (await _db.Orders.AsNoTracking().SingleAsync()).PickupCode;
        var note = await _db.Notifications.AsNoTracking().SingleAsync(n => n.UserId == "buyer");
        Assert.Contains($"kode {code}", note.Text);
    }

    [Fact]
    public async Task Place_cannot_exceed_quota()
    {
        var b = await SeedBatch(5);
        Assert.True((await Orders.PlaceAsync(b.Id, "buyer", 4, null)).Ok);

        var r = await Orders.PlaceAsync(b.Id, "buyer2", 2, null);

        Assert.False(r.Ok);
        Assert.Contains("tinggal 1", r.Error);
        Assert.Equal(4, (await Reload(b.Id)).Reserved);
    }

    [Fact]
    public async Task Sold_out_batch_rejects_orders()
    {
        var b = await SeedBatch(2);
        Assert.True((await Orders.PlaceAsync(b.Id, "buyer", 2, null)).Ok);
        Assert.Equal(BatchState.SoldOut, (await Reload(b.Id)).StateAt(Now));

        var r = await Orders.PlaceAsync(b.Id, "buyer2", 1, null);
        Assert.False(r.Ok);
        Assert.Contains("habis", r.Error);
    }

    [Fact]
    public async Task Seller_cannot_order_own_product_and_closed_batch_rejects()
    {
        var b = await SeedBatch();
        Assert.False((await Orders.PlaceAsync(b.Id, "seller", 1, null)).Ok);

        _clock.UtcNow = Now.AddHours(3);
        var r = await Orders.PlaceAsync(b.Id, "buyer", 1, null);
        Assert.False(r.Ok);
        Assert.Contains("ditutup", r.Error);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(11)]
    public async Task Quantity_must_be_between_1_and_10(int qty)
    {
        var b = await SeedBatch(50);
        Assert.False((await Orders.PlaceAsync(b.Id, "buyer", qty, null)).Ok);
    }

    [Fact]
    public async Task Buyer_update_adjusts_reserved_both_ways()
    {
        var b = await SeedBatch(6);
        var id = (await Orders.PlaceAsync(b.Id, "buyer", 2, null)).Id!.Value;
        Assert.True((await Orders.PlaceAsync(b.Id, "buyer2", 3, null)).Ok);

        Assert.True((await Orders.UpdateByBuyerAsync(id, "buyer", 3, "x")).Ok);
        Assert.Equal(6, (await Reload(b.Id)).Reserved);

        Assert.False((await Orders.UpdateByBuyerAsync(id, "buyer", 4, null)).Ok);
        Assert.Equal(6, (await Reload(b.Id)).Reserved);

        Assert.True((await Orders.UpdateByBuyerAsync(id, "buyer", 1, null)).Ok);
        Assert.Equal(4, (await Reload(b.Id)).Reserved);
    }

    [Fact]
    public async Task Other_user_cannot_edit_or_cancel_order()
    {
        var b = await SeedBatch();
        var id = (await Orders.PlaceAsync(b.Id, "buyer", 2, null)).Id!.Value;
        Assert.False((await Orders.UpdateByBuyerAsync(id, "buyer2", 1, null)).Ok);
        Assert.False((await Orders.CancelByBuyerAsync(id, "buyer2")).Ok);
        Assert.False((await Orders.SetStatusBySellerAsync(id, "buyer2", OrderStatus.Confirmed)).Ok);
    }

    [Fact]
    public async Task Buyer_cancel_releases_quota_and_is_blocked_after_close()
    {
        var b = await SeedBatch();
        var id = (await Orders.PlaceAsync(b.Id, "buyer", 4, null)).Id!.Value;
        Assert.True((await Orders.CancelByBuyerAsync(id, "buyer")).Ok);
        Assert.Equal(0, (await Reload(b.Id)).Reserved);
        var cancelled = await _db.Orders.AsNoTracking().SingleAsync();
        Assert.Equal(OrderStatus.Cancelled, cancelled.Status);
        Assert.Equal(CancelledBy.Buyer, cancelled.CancelledBy);

        var id2 = (await Orders.PlaceAsync(b.Id, "buyer", 1, null)).Id!.Value;
        _clock.UtcNow = Now.AddHours(3);
        Assert.False((await Orders.CancelByBuyerAsync(id2, "buyer")).Ok);
    }

    [Fact]
    public async Task Seller_status_flow_follows_allowed_transitions()
    {
        var b = await SeedBatch();
        var id = (await Orders.PlaceAsync(b.Id, "buyer", 2, null)).Id!.Value;

        Assert.False((await Orders.SetStatusBySellerAsync(id, "seller", OrderStatus.Completed, await CodeOf(id))).Ok);
        Assert.True((await Orders.SetStatusBySellerAsync(id, "seller", OrderStatus.Confirmed)).Ok);
        Assert.True((await Orders.SetStatusBySellerAsync(id, "seller", OrderStatus.Ready)).Ok);
        Assert.True((await Orders.SetStatusBySellerAsync(id, "seller", OrderStatus.Completed, await CodeOf(id))).Ok);
        Assert.False((await Orders.SetStatusBySellerAsync(id, "seller", OrderStatus.Cancelled)).Ok);

        var done = await _db.Orders.AsNoTracking().SingleAsync();
        Assert.True(done.IsPaid); // bayar di tempat otomatis lunas saat selesai
    }

    [Fact]
    public async Task Seller_cancel_releases_quota()
    {
        var b = await SeedBatch(3);
        var id = (await Orders.PlaceAsync(b.Id, "buyer", 3, null)).Id!.Value;
        Assert.True((await Orders.SetStatusBySellerAsync(id, "seller", OrderStatus.Cancelled)).Ok);
        Assert.Equal(0, (await Reload(b.Id)).Reserved);
        Assert.Equal(CancelledBy.Seller, (await _db.Orders.AsNoTracking().SingleAsync()).CancelledBy);
    }

    private BatchInput Input(int productId, int quota = 10, double closeH = 3) => new(
        productId, quota, Now.AddHours(closeH), Now.AddHours(closeH + 1), Now.AddHours(closeH + 2), "Gedung B", null);

    [Fact]
    public async Task Create_batch_validates_times_and_one_running_batch_per_product()
    {
        var b = await SeedBatch();
        // PO pertama masih berjalan
        Assert.Contains("masih punya PO", (await Batches.CreateAsync("seller", Input(b.ProductId))).Error);

        _clock.UtcNow = Now.AddHours(4); // PO pertama sudah tutup
        Assert.True((await Batches.CreateAsync("seller", Input(b.ProductId))).Ok);

        var badPickup = Input(b.ProductId) with { PickupStartAtUtc = Now.AddHours(1) };
        Assert.False((await Batches.CreateAsync("seller", badPickup)).Ok);
        Assert.False((await Batches.CreateAsync("seller", Input(b.ProductId, closeH: 0.01))).Ok);
        Assert.False((await Batches.CreateAsync("buyer", Input(b.ProductId))).Ok);
    }

    [Fact]
    public async Task Quota_cannot_go_below_reserved()
    {
        var b = await SeedBatch(10);
        Assert.True((await Orders.PlaceAsync(b.Id, "buyer", 6, null)).Ok);
        var current = await Reload(b.Id);
        var input = new BatchInput(b.ProductId, 5, current.OrderCloseAt, current.PickupStartAt, current.PickupEndAt, "Gedung B", null);

        Assert.False((await Batches.UpdateAsync(b.Id, "seller", input)).Ok);
        Assert.True((await Batches.UpdateAsync(b.Id, "seller", input with { Quota = 6 })).Ok);
        Assert.Equal(BatchState.SoldOut, (await Reload(b.Id)).StateAt(Now));
    }

    [Fact]
    public async Task Cancel_batch_cancels_active_orders()
    {
        var b = await SeedBatch();
        Assert.True((await Orders.PlaceAsync(b.Id, "buyer", 2, null)).Ok);
        Assert.True((await Orders.PlaceAsync(b.Id, "buyer2", 1, null)).Ok);

        Assert.True((await Batches.CancelAsync(b.Id, "seller")).Ok);

        var batch = await Reload(b.Id);
        Assert.Equal(BatchState.Cancelled, batch.StateAt(Now));
        Assert.All(await _db.Orders.AsNoTracking().ToListAsync(), o =>
        {
            Assert.Equal(OrderStatus.Cancelled, o.Status);
            Assert.Equal(CancelledBy.Seller, o.CancelledBy);
        });
        Assert.False((await Batches.DeleteAsync(b.Id, "seller")).Ok); // sudah punya pesanan
    }

    [Fact]
    public async Task Close_now_stops_new_orders()
    {
        var b = await SeedBatch();
        Assert.True((await Batches.CloseNowAsync(b.Id, "seller")).Ok);
        Assert.Equal(BatchState.Closed, (await Reload(b.Id)).StateAt(Now));
        Assert.False((await Orders.PlaceAsync(b.Id, "buyer", 1, null)).Ok);
    }

    [Fact]
    public async Task Empty_batch_can_be_deleted()
    {
        var b = await SeedBatch();
        Assert.True((await Batches.DeleteAsync(b.Id, "seller")).Ok);
        Assert.False(await _db.Batches.AnyAsync());
    }

    private PicksService Picks => new(_db, _clock);
    private ReviewService Reviews => new(_db, _clock);

    private Task<List<string>> TitlesFor(string userId) =>
        _db.Notifications.AsNoTracking().Where(n => n.UserId == userId).OrderBy(n => n.Id).Select(n => n.Title).ToListAsync();

    private Task<int> CodeOf(int orderId) => _db.Orders.AsNoTracking().Where(o => o.Id == orderId).Select(o => o.PickupCode).SingleAsync();

    [Fact]
    public async Task One_buyer_cannot_take_more_than_the_limit_in_one_batch()
    {
        var b = await SeedBatch(30);
        var first = (await Orders.PlaceAsync(b.Id, "buyer", 6, null)).Id!.Value;
        Assert.False((await Orders.PlaceAsync(b.Id, "buyer", 5, null)).Ok);
        Assert.True((await Orders.PlaceAsync(b.Id, "buyer", 4, null)).Ok);
        Assert.False((await Orders.UpdateByBuyerAsync(first, "buyer", 7, null)).Ok);
        Assert.True((await Orders.PlaceAsync(b.Id, "buyer2", 10, null)).Ok);
        Assert.True((await Orders.CancelByBuyerAsync(first, "buyer")).Ok);
        Assert.True((await Orders.PlaceAsync(b.Id, "buyer", 6, null)).Ok);
    }

    [Fact]
    public async Task Absurd_batch_dates_are_rejected_without_crashing()
    {
        var b = await SeedBatch();
        var batches = new BatchService(_db, _clock);
        var min = Wib.ToUtc(DateTime.MinValue);
        Assert.False((await batches.CreateAsync("seller", new(b.ProductId, 5, min, min, min.AddHours(1), "x", null))).Ok);
        var late = new DateTime(9999, 12, 31, 18, 0, 0, DateTimeKind.Utc);
        Assert.False((await batches.CreateAsync("seller", new(b.ProductId, 5, Now.AddDays(1), late, late.AddHours(1), "x", null))).Ok);
    }

    [Fact]
    public async Task Expired_demo_batches_are_reopened_once()
    {
        var b = await SeedBatch();
        _db.ChangeTracker.Clear();
        var later = Now.AddDays(10);
        Assert.Equal(0, await DemoBatches.RefreshAsync(_db, later)); // bukan akun contoh

        await _db.Users.Where(u => u.Id == "seller").ExecuteUpdateAsync(s => s.SetProperty(u => u.Email, "x@legits.test"));
        Assert.Equal(1, await DemoBatches.RefreshAsync(_db, later));
        Assert.Equal(0, await DemoBatches.RefreshAsync(_db, later)); // sudah ada yang berjalan

        var fresh = await _db.Batches.AsNoTracking().SingleAsync(x => x.Id != b.Id);
        Assert.True(fresh.OrderCloseAt > later && fresh.PickupStartAt >= fresh.OrderCloseAt);
        Assert.Equal(b.Quota, fresh.Quota);
    }

    [Fact]
    public async Task Order_completes_only_with_the_buyers_code()
    {
        var b = await SeedBatch();
        var id = (await Orders.PlaceAsync(b.Id, "buyer", 1, null)).Id!.Value;
        await Orders.SetStatusBySellerAsync(id, "seller", OrderStatus.Confirmed);
        var code = await CodeOf(id);
        Assert.False((await Orders.SetStatusBySellerAsync(id, "seller", OrderStatus.Completed)).Ok);
        Assert.False((await Orders.SetStatusBySellerAsync(id, "seller", OrderStatus.Completed, code + 1)).Ok);
        Assert.True((await Orders.SetStatusBySellerAsync(id, "seller", OrderStatus.Completed, code)).Ok);
    }

    private StoredImage Proof()
    {
        var image = new StoredImage { Id = Guid.NewGuid(), Data = [1], ContentType = "image/png", IsPrivate = true, CreatedAt = Now };
        _db.Images.Add(image);
        return image;
    }

    [Fact]
    public async Task Favorite_and_follow_are_idempotent_and_not_for_own_shop()
    {
        var b = await SeedBatch();
        Assert.True((await Picks.SetFavoriteAsync("buyer", b.ProductId, true)).Ok);
        Assert.True((await Picks.SetFavoriteAsync("buyer", b.ProductId, true)).Ok);
        Assert.True((await Picks.SetFollowAsync("buyer", "seller", true)).Ok);
        Assert.True((await Picks.SetFollowAsync("buyer", "seller", true)).Ok);
        Assert.Equal(1, await _db.Favorites.CountAsync());
        Assert.Equal(1, await _db.Follows.CountAsync());

        Assert.False((await Picks.SetFavoriteAsync("seller", b.ProductId, true)).Ok);
        Assert.False((await Picks.SetFollowAsync("seller", "seller", true)).Ok);
        Assert.False((await Picks.SetFavoriteAsync("buyer", 999, true)).Ok);
        Assert.False((await Picks.SetFollowAsync("buyer", "tidak-ada", true)).Ok);

        Assert.True((await Picks.SetFavoriteAsync("buyer", b.ProductId, false)).Ok);
        Assert.True((await Picks.SetFollowAsync("buyer", "seller", false)).Ok);
        Assert.Equal(0, await _db.Favorites.CountAsync() + await _db.Follows.CountAsync());
    }

    [Fact]
    public async Task Opening_batch_notifies_each_fan_once()
    {
        var b = await SeedBatch();
        await Picks.SetFavoriteAsync("buyer", b.ProductId, true);
        await Picks.SetFollowAsync("buyer", "seller", true);
        await Picks.SetFollowAsync("buyer2", "seller", true);
        _clock.UtcNow = Now.AddHours(4);

        Assert.True((await Batches.CreateAsync("seller", Input(b.ProductId))).Ok);

        Assert.Contains("Menu favoritmu", Assert.Single(await TitlesFor("buyer")));
        Assert.Contains("buka PO Risol", Assert.Single(await TitlesFor("buyer2")));
        Assert.Empty(await TitlesFor("seller"));
    }

    [Fact]
    public async Task Order_events_notify_the_other_side()
    {
        var b = await SeedBatch();
        var id = (await Orders.PlaceAsync(b.Id, "buyer", 2, null)).Id!.Value;
        await Orders.UpdateByBuyerAsync(id, "buyer", 3, null);
        await Orders.UpdateByBuyerAsync(id, "buyer", 3, "catatan saja"); // jumlah tetap, tidak perlu notifikasi
        await Orders.SetStatusBySellerAsync(id, "seller", OrderStatus.Confirmed);
        await Orders.SetStatusBySellerAsync(id, "seller", OrderStatus.Ready);
        await Orders.SetStatusBySellerAsync(id, "seller", OrderStatus.Completed, await CodeOf(id));
        Assert.False((await Orders.SetStatusBySellerAsync(id, "seller", OrderStatus.Ready)).Ok); // ditolak, tanpa notifikasi

        Assert.Equal(["Pesanan baru dari buyer", "buyer mengubah pesanan"], await TitlesFor("seller"));
        Assert.Equal(["Pesananmu dikonfirmasi", "Pesananmu siap diambil", "Pesanan selesai, gimana rasanya?"], await TitlesFor("buyer"));
    }

    [Fact]
    public async Task Cancelling_or_moving_batch_notifies_active_buyers_only()
    {
        var b = await SeedBatch();
        await Orders.PlaceAsync(b.Id, "buyer", 1, null);
        var gone = (await Orders.PlaceAsync(b.Id, "buyer2", 1, null)).Id!.Value;
        await Orders.CancelByBuyerAsync(gone, "buyer2");
        var now = await Reload(b.Id);
        var same = new BatchInput(b.ProductId, 12, now.OrderCloseAt, now.PickupStartAt, now.PickupEndAt, "Gedung B", null);

        Assert.True((await Batches.UpdateAsync(b.Id, "seller", same)).Ok); // hanya kuota
        Assert.Empty(await TitlesFor("buyer"));
        Assert.True((await Batches.UpdateAsync(b.Id, "seller", same with { PickupLocation = "Kantin" })).Ok);
        Assert.True((await Batches.CancelAsync(b.Id, "seller")).Ok);

        Assert.Equal(["Jadwal ambil Risol berubah", "PO Risol dibatalkan penjual"], await TitlesFor("buyer"));
        Assert.Empty(await TitlesFor("buyer2"));
    }

    [Fact]
    public void Reopen_schedule_keeps_hours_and_moves_to_next_possible_day()
    {
        var old = new Batch { OrderCloseAt = Now.AddHours(-2), PickupStartAt = Now.AddHours(-1), PickupEndAt = Now };
        Assert.Equal((Now.AddHours(22), Now.AddHours(23), Now.AddHours(24)), BatchService.NextSchedule(old, Now));

        // Jam tutup yang tinggal 30 menit lagi terlalu mepet, jadi pindah ke besoknya.
        old.OrderCloseAt = Now.AddDays(-5).AddMinutes(30);
        Assert.Equal(Now.AddDays(1).AddMinutes(30), BatchService.NextSchedule(old, Now).Close);
    }

    [Fact]
    public async Task Replacing_product_photo_keeps_the_new_one()
    {
        var b = await SeedBatch();
        var images = new ImageService(_db, _clock);
        var product = await _db.Products.SingleAsync();
        product.Image = Proof();
        await _db.SaveChangesAsync();
        _db.ChangeTracker.Clear();

        product = await _db.Products.SingleAsync();
        var old = product.ImageId;
        var next = Proof();
        product.Image = next;
        images.Remove(old);
        await _db.SaveChangesAsync();

        Assert.Equal(next.Id, (await _db.Products.AsNoTracking().SingleAsync(p => p.Id == b.ProductId)).ImageId);
        Assert.Equal(next.Id, (await _db.Images.AsNoTracking().SingleAsync()).Id);
    }

    [Theory]
    [InlineData(" 5025201001@student.its.ac.id ", true)]
    [InlineData("Dosen@ITS.ac.id", true)]
    [InlineData("a@gmail.com", false)]
    [InlineData("a@its.ac.id.penipu.com", false)]
    [InlineData("a@fakeits.ac.id", false)]
    [InlineData("a@b@its.ac.id", false)]
    [InlineData("@its.ac.id", false)]
    public void Only_its_addresses_are_accepted(string input, bool accepted) =>
        Assert.Equal(accepted, ItsEmail.Normalize(input) is not null);

    [Fact]
    public async Task Review_reply_only_by_seller_and_notifies_once()
    {
        var b = await SeedBatch();
        var id = (await Orders.PlaceAsync(b.Id, "buyer", 1, null)).Id!.Value;
        Assert.False((await Reviews.SaveAsync(id, "buyer", 5, "Enak")).Ok); // belum selesai
        await Orders.SetStatusBySellerAsync(id, "seller", OrderStatus.Confirmed);
        await Orders.SetStatusBySellerAsync(id, "seller", OrderStatus.Completed, await CodeOf(id));
        Assert.False((await Reviews.SaveAsync(id, "buyer", 6, null)).Ok);
        Assert.True((await Reviews.SaveAsync(id, "buyer", 5, "Enak")).Ok);
        Assert.True((await Reviews.SaveAsync(id, "buyer", 4, "Enak banget")).Ok);

        Assert.False((await Reviews.ReplyAsync(id, "buyer", "bukan penjual")).Ok);
        Assert.False((await Reviews.ReplyAsync(id, "seller", new string('x', 401))).Ok);
        Assert.True((await Reviews.ReplyAsync(id, "seller", " Makasih! ")).Ok);
        Assert.True((await Reviews.ReplyAsync(id, "seller", "Makasih ya!")).Ok);

        var review = await _db.Reviews.AsNoTracking().SingleAsync();
        Assert.Equal("Makasih ya!", review.Reply);
        Assert.Equal(DateTimeKind.Utc, review.RepliedAt!.Value.Kind);
        Assert.Single(await TitlesFor("buyer"), t => t.Contains("membalas ulasanmu"));
        Assert.Single(await TitlesFor("seller"), t => t.Contains("memberi 5 bintang"));

        Assert.True((await Reviews.ReplyAsync(id, "seller", "")).Ok);
        Assert.Null((await _db.Reviews.AsNoTracking().SingleAsync()).Reply);
    }

    [Fact]
    public async Task Many_buyers_never_oversell()
    {
        var b = await SeedBatch(5);
        // Setiap "request" memakai DbContext sendiri seperti di aplikasi asli.
        var users = Enumerable.Range(0, 8).Select(i => $"u{i}").ToList();
        foreach (var u in users) AddUser(u);
        await _db.SaveChangesAsync();

        var results = new List<ServiceResult>();
        foreach (var u in users)
        {
            await using var ctx = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options);
            results.Add(await new OrderService(ctx, _clock).PlaceAsync(b.Id, u, 1, null));
        }

        Assert.Equal(5, results.Count(r => r.Ok));
        Assert.Equal(5, (await Reload(b.Id)).Reserved);
    }
}

public class HelperTests
{
    [Fact]
    public void Wib_round_trips_and_formats()
    {
        var utc = new DateTime(2026, 12, 14, 5, 0, 0, DateTimeKind.Utc);
        Assert.Equal(new DateTime(2026, 12, 14, 12, 0, 0), Wib.ToWib(utc));
        Assert.Equal(utc, Wib.ToUtc(Wib.ToWib(utc)));
        Assert.Equal("2026-12-14T12:00", Wib.InputValue(utc));
        Assert.Equal("Rp15.000", Wib.Rupiah(15000));
    }

    [Theory]
    [InlineData("0812-3456-7890", "6281234567890")]
    [InlineData("+62 812 3456 7890", "6281234567890")]
    [InlineData("6281234567890", "6281234567890")]
    public void Phone_normalizes(string input, string expected) =>
        Assert.Equal(expected, Legits.ViewModels.Phone.Normalize(input));

    [Fact]
    public void Image_sniffing_accepts_only_real_images()
    {
        Assert.Equal("image/jpeg", ImageService.Sniff([0xFF, 0xD8, 0xFF, 0xE0]));
        Assert.Equal("image/png", ImageService.Sniff([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]));
        Assert.Equal("image/webp", ImageService.Sniff("RIFF\0\0\0\0WEBP"u8));
        Assert.Null(ImageService.Sniff("<svg onload=alert(1)>"u8));
    }
}
