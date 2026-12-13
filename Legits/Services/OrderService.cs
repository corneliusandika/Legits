using Microsoft.EntityFrameworkCore;
using Legits.Data;
using Legits.Models;

namespace Legits.Services;

public record ServiceResult(bool Ok, string? Error = null, int? Id = null)
{
    public static ServiceResult Success(int? id = null) => new(true, null, id);
    public static ServiceResult Fail(string error) => new(false, error);
}

/// <summary>
/// Logika pesanan dan kuota. Kuota dipesan lewat UPDATE bersyarat yang atomik
/// (Reserved + qty &lt;= Quota) sehingga dua pembeli yang memesan bersamaan tidak bisa melebihi kuota.
/// </summary>
public class OrderService(AppDbContext db, TimeProvider clock)
{
    public const int MaxPerOrder = 10;

    private static readonly string PerBuyer = $"Maksimal {MaxPerOrder} porsi per orang dalam satu PO.";

    private Task<int> OtherPortionsAsync(int batchId, string buyerId, int exceptOrderId) =>
        db.Orders.Where(o => o.BatchId == batchId && o.BuyerId == buyerId && o.Id != exceptOrderId && o.Status != OrderStatus.Cancelled)
            .SumAsync(o => o.Quantity);

    private DateTime Now => clock.GetUtcNow().UtcDateTime;

    public async Task<ServiceResult> PlaceAsync(int batchId, string buyerId, int quantity, string? note)
    {
        if (quantity is < 1 or > MaxPerOrder)
            return ServiceResult.Fail($"Jumlah harus antara 1 dan {MaxPerOrder} porsi.");

        var batch = await db.Batches.Include(b => b.Product).ThenInclude(p => p.Seller).AsNoTracking().FirstOrDefaultAsync(b => b.Id == batchId);
        if (batch is null || batch.Product.IsArchived)
            return ServiceResult.Fail("PO ini tidak ditemukan.");
        if (batch.Product.SellerId == buyerId)
            return ServiceResult.Fail("Kamu tidak bisa memesan produkmu sendiri.");

        var state = batch.StateAt(Now);
        if (state != BatchState.Open)
            return ServiceResult.Fail(state switch
            {
                BatchState.SoldOut => "Yah, porsinya sudah habis.",
                BatchState.Cancelled => "PO ini dibatalkan penjual.",
                _ => "PO ini sudah ditutup."
            });

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync();
            var now = Now;

            if (!await TryReserveAsync(batchId, quantity, now))
            {
                await tx.RollbackAsync();
                var remaining = await db.Batches.Where(b => b.Id == batchId).Select(b => b.Quota - b.Reserved).FirstAsync();
                return remaining <= 0
                    ? ServiceResult.Fail("Yah, porsinya sudah habis.")
                    : ServiceResult.Fail($"Sisa porsi tinggal {remaining}. Kurangi jumlah pesananmu.");
            }

            // Baris PO sudah terkunci oleh TryReserveAsync, jadi pesanan lain di PO ini menunggu.
            if (await OtherPortionsAsync(batchId, buyerId, 0) + quantity > MaxPerOrder)
            {
                await tx.RollbackAsync();
                return ServiceResult.Fail(PerBuyer);
            }
            var taken = await db.Orders.Where(o => o.BatchId == batchId).Select(o => o.PickupCode).ToHashSetAsync();
            var order = new Order
            {
                PickupCode = Order.NewPickupCode(taken),
                BatchId = batchId,
                BuyerId = buyerId,
                Quantity = quantity,
                UnitPrice = batch.Product.Price,
                Note = Clean(note),
                Status = OrderStatus.Pending,
                CreatedAt = now,
                UpdatedAt = now
            };
            db.Orders.Add(order);
            await db.SaveChangesAsync();
            var buyer = await BuyerNameAsync(buyerId);
            db.Notify(batch.Product.SellerId, $"Pesanan baru dari {buyer}", $"{quantity}× {batch.Product.Name}, total {Wib.Rupiah(order.Total)}.", SellerUrl(order), now);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return ServiceResult.Success(order.Id);
        });
    }

    public async Task<ServiceResult> UpdateByBuyerAsync(int orderId, string buyerId, int quantity, string? note)
    {
        if (quantity is < 1 or > MaxPerOrder)
            return ServiceResult.Fail($"Jumlah harus antara 1 dan {MaxPerOrder} porsi.");

        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync();
            var now = Now;
            var order = await LoadForBuyerAsync(orderId, buyerId);
            if (order is null) return ServiceResult.Fail("Pesanan tidak ditemukan.");
            if (!order.BuyerCanEdit(now))
                return ServiceResult.Fail("Pesanan ini sudah tidak bisa diubah.");

            var delta = quantity - order.Quantity;
            if (delta > 0 && await OtherPortionsAsync(order.BatchId, buyerId, order.Id) + quantity > MaxPerOrder)
                return ServiceResult.Fail(PerBuyer);
            if (delta > 0 && !await TryReserveAsync(order.BatchId, delta, now))
            {
                await tx.RollbackAsync();
                return ServiceResult.Fail("Sisa porsi tidak cukup untuk menambah jumlah.");
            }
            if (delta < 0)
                await ReleaseAsync(order.BatchId, -delta);
            if (delta != 0)
                db.Notify(order.Batch.Product.SellerId, $"{order.Buyer.FirstName} mengubah pesanan",
                    $"{order.Batch.Product.Name}: dari {order.Quantity} jadi {quantity} porsi.", SellerUrl(order), now);

            order.Quantity = quantity;
            order.Note = Clean(note);
            order.UpdatedAt = now;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return ServiceResult.Success(order.Id);
        });
    }

    public async Task<ServiceResult> CancelByBuyerAsync(int orderId, string buyerId)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync();
            var now = Now;
            var order = await LoadForBuyerAsync(orderId, buyerId);
            if (order is null) return ServiceResult.Fail("Pesanan tidak ditemukan.");
            if (!order.BuyerCanCancel(now))
                return ServiceResult.Fail("Pesanan ini sudah tidak bisa dibatalkan. Hubungi penjual lewat WhatsApp.");

            await ReleaseAsync(order.BatchId, order.Quantity);
            order.Status = OrderStatus.Cancelled;
            order.CancelledBy = CancelledBy.Buyer;
            order.UpdatedAt = now;
            db.Notify(order.Batch.Product.SellerId, $"{order.Buyer.FirstName} membatalkan pesanan",
                $"{order.Quantity}× {order.Batch.Product.Name}. Porsinya sudah dilepas lagi."
                + (order.IsPaid ? " Pesanannya sudah ditandai lunas, jadi kembalikan uangnya." : ""), SellerUrl(order), now);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return ServiceResult.Success(order.Id);
        });
    }

    /// <summary>Status berikutnya yang boleh dipilih penjual.</summary>
    public static IReadOnlyList<OrderStatus> NextStatuses(OrderStatus current) => current switch
    {
        OrderStatus.Pending => [OrderStatus.Confirmed, OrderStatus.Ready, OrderStatus.Cancelled],
        OrderStatus.Confirmed => [OrderStatus.Ready, OrderStatus.Completed, OrderStatus.Cancelled],
        OrderStatus.Ready => [OrderStatus.Completed, OrderStatus.Cancelled],
        _ => []
    };

    public async Task<ServiceResult> SetStatusBySellerAsync(int orderId, string sellerId, OrderStatus next, int? pickupCode = null)
    {
        var strategy = db.Database.CreateExecutionStrategy();
        return await strategy.ExecuteAsync(async () =>
        {
            db.ChangeTracker.Clear();
            await using var tx = await db.Database.BeginTransactionAsync();
            var order = await db.Orders.Include(o => o.Batch).ThenInclude(b => b.Product)
                .FirstOrDefaultAsync(o => o.Id == orderId && o.Batch.Product.SellerId == sellerId);
            if (order is null) return ServiceResult.Fail("Pesanan tidak ditemukan.");
            if (!NextStatuses(order.Status).Contains(next))
                return ServiceResult.Fail("Perubahan status itu tidak diizinkan.");
            if (next == OrderStatus.Completed && pickupCode != order.PickupCode)
                return ServiceResult.Fail("Kode ambilnya tidak cocok. Minta pembeli menunjukkan kode di halaman Pesanan.");

            if (next == OrderStatus.Cancelled)
            {
                await ReleaseAsync(order.BatchId, order.Quantity);
                order.CancelledBy = CancelledBy.Seller;
            }
            if (next == OrderStatus.Completed)
                order.IsPaid = true;

            order.Status = next;
            order.UpdatedAt = Now;
            NotifyStatus(order);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            return ServiceResult.Success(order.Id);
        });
    }

    public async Task<ServiceResult> SetPaidBySellerAsync(int orderId, string sellerId, bool paid)
    {
        var order = await db.Orders.Include(o => o.Batch).ThenInclude(b => b.Product)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.Batch.Product.SellerId == sellerId);
        if (order is null) return ServiceResult.Fail("Pesanan tidak ditemukan.");
        if (order.Status == OrderStatus.Cancelled) return ServiceResult.Fail("Pesanan ini sudah dibatalkan.");
        if (paid && !order.IsPaid)
            db.Notify(order.BuyerId, "Pembayaranmu sudah diterima", $"{order.Quantity}× {order.Batch.Product.Name}, {Wib.Rupiah(order.Total)}.", BuyerUrl(order), Now);
        order.IsPaid = paid;
        order.UpdatedAt = Now;
        await db.SaveChangesAsync();
        return ServiceResult.Success(order.Id);
    }

    private void NotifyStatus(Order o)
    {
        var menu = $"{o.Quantity}× {o.Batch.Product.Name}";
        var (title, text, url) = o.Status switch
        {
            OrderStatus.Confirmed => ("Pesananmu dikonfirmasi", $"{menu}. Ambil {Wib.Range(o.Batch.PickupStartAt, o.Batch.PickupEndAt)}.", BuyerUrl(o)),
            OrderStatus.Ready => ("Pesananmu siap diambil", $"{menu} di {o.Batch.PickupLocation}. Tunjukkan kode {o.PickupCode}.", BuyerUrl(o)),
            OrderStatus.Completed => ("Pesanan selesai, gimana rasanya?", $"Tulis ulasan untuk {o.Batch.Product.Name}.", $"/pesanan/{o.Id}/ulasan"),
            _ => ("Pesananmu dibatalkan penjual", $"{menu}. Kalau sudah bayar, hubungi penjual untuk pengembalian.", BuyerUrl(o))
        };
        db.Notify(o.BuyerId, title, text, url, o.UpdatedAt);
    }

    private Task<Order?> LoadForBuyerAsync(int orderId, string buyerId) =>
        db.Orders.Include(o => o.Buyer).Include(o => o.Batch).ThenInclude(b => b.Product).ThenInclude(p => p.Seller)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.BuyerId == buyerId);

    private async Task<string> BuyerNameAsync(string id) => (await db.Users.AsNoTracking().FirstAsync(u => u.Id == id)).FirstName;

    private static string SellerUrl(Order o) => $"/dapur/po/{o.BatchId}#o-{o.Id}";

    private static string BuyerUrl(Order o) => $"/pesanan/{o.Id}";

    private async Task<bool> TryReserveAsync(int batchId, int quantity, DateTime now)
    {
        var rows = await db.Batches
            .Where(b => b.Id == batchId && !b.IsCancelled && b.OrderCloseAt > now && b.Reserved + quantity <= b.Quota)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Reserved, b => b.Reserved + quantity));
        return rows == 1;
    }

    private Task<int> ReleaseAsync(int batchId, int quantity) =>
        db.Batches
            .Where(b => b.Id == batchId && b.Reserved >= quantity)
            .ExecuteUpdateAsync(s => s.SetProperty(b => b.Reserved, b => b.Reserved - quantity));

    private static string? Clean(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
