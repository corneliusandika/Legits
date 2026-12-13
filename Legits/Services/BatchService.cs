using Microsoft.EntityFrameworkCore;
using Legits.Data;
using Legits.Models;

namespace Legits.Services;

/// <summary>Data sesi PO dari form. Semua waktu dalam UTC.</summary>
public record BatchInput(
    int ProductId,
    int Quota,
    DateTime OrderCloseAtUtc,
    DateTime PickupStartAtUtc,
    DateTime PickupEndAtUtc,
    string PickupLocation,
    string? Note);

public class BatchService(AppDbContext db, TimeProvider clock)
{
    public const int MaxQuota = 500;

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    /// <summary>Batch yang masih berjalan: belum dibatalkan dan belum lewat waktu tutup.</summary>
    public static IQueryable<Batch> Running(IQueryable<Batch> q, DateTime now) =>
        q.Where(b => !b.IsCancelled && b.OrderCloseAt > now);

    public async Task<ServiceResult> CreateAsync(string sellerId, BatchInput input)
    {
        var product = await db.Products.Include(p => p.Seller).FirstOrDefaultAsync(p => p.Id == input.ProductId && p.SellerId == sellerId);
        if (product is null) return ServiceResult.Fail("Produk tidak ditemukan.");
        if (product.IsArchived) return ServiceResult.Fail("Produk ini sudah diarsipkan.");

        var error = Validate(input, reserved: 0, closeChanged: true);
        if (error is not null) return ServiceResult.Fail(error);

        if (await Running(db.Batches, Now).AnyAsync(b => b.ProductId == product.Id))
            return ServiceResult.Fail("Produk ini masih punya PO yang berjalan. Tutup atau batalkan dulu PO sebelumnya.");

        var batch = new Batch
        {
            ProductId = product.Id,
            Quota = input.Quota,
            OrderCloseAt = input.OrderCloseAtUtc,
            PickupStartAt = input.PickupStartAtUtc,
            PickupEndAt = input.PickupEndAtUtc,
            PickupLocation = input.PickupLocation.Trim(),
            Note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim(),
            CreatedAt = Now
        };
        db.Batches.Add(batch);
        await NotifyOpenedAsync(product, batch);
        await db.SaveChangesAsync();
        return ServiceResult.Success(batch.Id);
    }

    public async Task<ServiceResult> UpdateAsync(int batchId, string sellerId, BatchInput input)
    {
        var batch = await db.Batches.Include(b => b.Product).ThenInclude(p => p.Seller)
            .FirstOrDefaultAsync(b => b.Id == batchId && b.Product.SellerId == sellerId);
        if (batch is null) return ServiceResult.Fail("PO tidak ditemukan.");
        if (batch.IsCancelled) return ServiceResult.Fail("PO yang sudah dibatalkan tidak bisa diubah.");

        var closeChanged = input.OrderCloseAtUtc != batch.OrderCloseAt;
        var error = Validate(input, batch.Reserved, closeChanged);
        if (error is not null) return ServiceResult.Fail(error);

        // Membuka ulang PO yang sudah tutup tidak boleh bentrok dengan PO lain untuk produk yang sama.
        if (closeChanged && batch.OrderCloseAt <= Now &&
            await Running(db.Batches, Now).AnyAsync(b => b.ProductId == batch.ProductId && b.Id != batch.Id))
            return ServiceResult.Fail("Produk ini sudah punya PO lain yang berjalan.");

        // Kuota diubah secara atomik supaya tidak bisa turun di bawah porsi yang baru saja dipesan.
        var rows = await db.Batches
            .Where(b => b.Id == batchId && b.Reserved <= input.Quota)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Quota, input.Quota));
        if (rows == 0)
            return ServiceResult.Fail("Kuota tidak boleh lebih kecil dari porsi yang sudah dipesan.");

        var reopened = closeChanged && batch.OrderCloseAt <= Now;
        var pickupChanged = Minute(batch.PickupStartAt) != Minute(input.PickupStartAtUtc)
                            || Minute(batch.PickupEndAt) != Minute(input.PickupEndAtUtc)
                            || batch.PickupLocation != input.PickupLocation.Trim();

        batch.Quota = input.Quota;
        batch.OrderCloseAt = input.OrderCloseAtUtc;
        batch.PickupStartAt = input.PickupStartAtUtc;
        batch.PickupEndAt = input.PickupEndAtUtc;
        batch.PickupLocation = input.PickupLocation.Trim();
        batch.Note = string.IsNullOrWhiteSpace(input.Note) ? null : input.Note.Trim();
        db.Entry(batch).Property(b => b.Quota).IsModified = false;

        if (reopened) await NotifyOpenedAsync(batch.Product, batch);
        if (pickupChanged)
        {
            var active = await db.Orders.Where(o => o.BatchId == batchId &&
                (o.Status == OrderStatus.Pending || o.Status == OrderStatus.Confirmed || o.Status == OrderStatus.Ready)).ToListAsync();
            foreach (var o in active)
                db.Notify(o.BuyerId, $"Jadwal ambil {batch.Product.Name} berubah",
                    $"Sekarang {Wib.Range(batch.PickupStartAt, batch.PickupEndAt)} di {batch.PickupLocation}.", $"/pesanan/{o.Id}", Now);
        }
        await db.SaveChangesAsync();
        return ServiceResult.Success(batch.Id);
    }

    public async Task<ServiceResult> CloseNowAsync(int batchId, string sellerId)
    {
        var batch = await db.Batches.Include(b => b.Product)
            .FirstOrDefaultAsync(b => b.Id == batchId && b.Product.SellerId == sellerId);
        if (batch is null) return ServiceResult.Fail("PO tidak ditemukan.");
        var now = Now;
        if (batch.IsCancelled || batch.OrderCloseAt <= now) return ServiceResult.Fail("PO ini sudah tidak menerima pesanan.");

        batch.OrderCloseAt = now;
        if (batch.PickupStartAt < now) batch.PickupStartAt = now;
        if (batch.PickupEndAt <= batch.PickupStartAt) batch.PickupEndAt = batch.PickupStartAt.AddHours(1);
        await db.SaveChangesAsync();
        return ServiceResult.Success(batch.Id);
    }

    public async Task<ServiceResult> CancelAsync(int batchId, string sellerId)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync();
            var batch = await db.Batches.Include(b => b.Product).Include(b => b.Orders)
                .FirstOrDefaultAsync(b => b.Id == batchId && b.Product.SellerId == sellerId);
            if (batch is null) return ServiceResult.Fail("PO tidak ditemukan.");
            if (batch.IsCancelled) return ServiceResult.Fail("PO ini sudah dibatalkan.");
            if (batch.Orders.Any(o => o.Status == OrderStatus.Completed))
                return ServiceResult.Fail("PO yang sudah punya pesanan selesai tidak bisa dibatalkan.");

            var now = Now;
            foreach (var o in batch.Orders.Where(o => o.IsActive))
            {
                o.Status = OrderStatus.Cancelled;
                o.CancelledBy = CancelledBy.Seller;
                o.UpdatedAt = now;
                db.Notify(o.BuyerId, $"PO {batch.Product.Name} dibatalkan penjual",
                    "Pesananmu ikut dibatalkan. Kalau sudah bayar, hubungi penjual untuk pengembalian.", $"/pesanan/{o.Id}", now);
            }
            batch.IsCancelled = true;
            batch.Reserved = 0;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return ServiceResult.Success(batch.Id);
        });
    }

    public async Task<ServiceResult> DeleteAsync(int batchId, string sellerId)
    {
        var batch = await db.Batches.Include(b => b.Product)
            .FirstOrDefaultAsync(b => b.Id == batchId && b.Product.SellerId == sellerId);
        if (batch is null) return ServiceResult.Fail("PO tidak ditemukan.");
        if (await db.Orders.AnyAsync(o => o.BatchId == batchId))
            return ServiceResult.Fail("PO yang sudah punya pesanan tidak bisa dihapus. Batalkan saja.");
        db.Batches.Remove(batch);
        await db.SaveChangesAsync();
        return ServiceResult.Success();
    }

    /// <summary>Jadwal untuk membuka PO lagi: jam yang sama seperti PO lama, digeser ke hari terdekat yang masih sempat.</summary>
    public static (DateTime Close, DateTime Start, DateTime End) NextSchedule(Batch old, DateTime now)
    {
        var close = Minute(old.OrderCloseAt);
        var days = Math.Max(1, (int)Math.Ceiling((now.AddHours(1) - close).TotalDays));
        return (close.AddDays(days), Minute(old.PickupStartAt).AddDays(days), Minute(old.PickupEndAt).AddDays(days));
    }

    private static DateTime Minute(DateTime t) => new(t.Ticks - t.Ticks % TimeSpan.TicksPerMinute, t.Kind);

    /// <summary>Mengabari orang yang memfavoritkan menunya atau mengikuti tokonya. Satu orang satu notifikasi.</summary>
    private async Task NotifyOpenedAsync(Product product, Batch batch)
    {
        var fans = await db.Favorites.Where(f => f.ProductId == product.Id).Select(f => f.UserId).ToListAsync();
        var followers = await db.Follows.Where(f => f.SellerId == product.SellerId).Select(f => f.FollowerId).ToListAsync();
        var text = $"Pesan sebelum {Wib.Short(batch.OrderCloseAt)}. Kuota {batch.Quota} porsi.";
        foreach (var id in fans.Union(followers).Where(id => id != product.SellerId))
            db.Notify(id, fans.Contains(id) ? $"Menu favoritmu, {product.Name}, buka PO" : $"{product.Seller.DisplayShopName} buka PO {product.Name}",
                text, $"/menu/{product.Id}", Now);
    }

    private string? Validate(BatchInput i, int reserved, bool closeChanged)
    {
        if (i.Quota < 1 || i.Quota > MaxQuota) return $"Kuota harus antara 1 dan {MaxQuota} porsi.";
        if (i.Quota < reserved) return $"Sudah ada {reserved} porsi yang dipesan, kuota tidak boleh lebih kecil.";
        if (string.IsNullOrWhiteSpace(i.PickupLocation)) return "Titik ambil wajib diisi.";
        if (closeChanged && i.OrderCloseAtUtc <= Now.AddMinutes(5))
            return "Waktu tutup PO minimal 5 menit dari sekarang.";
        if (i.OrderCloseAtUtc > Now.AddDays(30)) return "Waktu tutup PO maksimal 30 hari dari sekarang.";
        if (i.PickupStartAtUtc < i.OrderCloseAtUtc) return "Waktu ambil harus sesudah PO ditutup.";
        if (i.PickupEndAtUtc <= i.PickupStartAtUtc) return "Jam selesai ambil harus sesudah jam mulai.";
        if (i.PickupEndAtUtc - i.PickupStartAtUtc > TimeSpan.FromHours(12)) return "Jendela ambil maksimal 12 jam.";
        if (i.PickupStartAtUtc > i.OrderCloseAtUtc.AddDays(3)) return "Waktu ambil maksimal 3 hari setelah PO ditutup.";
        return null;
    }
}
