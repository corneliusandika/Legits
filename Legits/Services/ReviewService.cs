using Microsoft.EntityFrameworkCore;
using Legits.Data;
using Legits.Models;

namespace Legits.Services;

public class ReviewService(AppDbContext db, TimeProvider clock)
{
    public const int MaxReply = 400;

    public async Task<ServiceResult> SaveAsync(int orderId, string buyerId, int rating, string? comment)
    {
        var order = await db.Orders.Include(o => o.Review).Include(o => o.Buyer).Include(o => o.Batch).ThenInclude(b => b.Product)
            .FirstOrDefaultAsync(o => o.Id == orderId && o.BuyerId == buyerId);
        if (order is null) return ServiceResult.Fail("Pesanan tidak ditemukan.");
        if (order.Status != OrderStatus.Completed) return ServiceResult.Fail("Ulasan bisa ditulis setelah pesanan selesai.");
        if (rating is < 1 or > 5) return ServiceResult.Fail("Pilih 1–5 bintang.");

        var now = clock.GetUtcNow().UtcDateTime;
        comment = string.IsNullOrWhiteSpace(comment) ? null : comment.Trim();
        if (order.Review is null)
        {
            order.Review = new Review { Rating = rating, Comment = comment, CreatedAt = now, UpdatedAt = now };
            db.Notify(order.Batch.Product.SellerId, $"{order.Buyer.FirstName} memberi {rating} bintang",
                comment ?? order.Batch.Product.Name, $"/dapur/ulasan#ulasan-{order.Id}", now);
        }
        else
        {
            order.Review.Rating = rating;
            order.Review.Comment = comment;
            order.Review.UpdatedAt = now;
        }
        await db.SaveChangesAsync();
        return ServiceResult.Success(order.Id);
    }

    /// <summary>Balasan penjual. Teks kosong menghapus balasan. Pembeli dikabari hanya saat balasan pertama.</summary>
    public async Task<ServiceResult> ReplyAsync(int orderId, string sellerId, string? reply)
    {
        var review = await db.Reviews.Include(r => r.Order).ThenInclude(o => o.Batch).ThenInclude(b => b.Product).ThenInclude(p => p.Seller)
            .FirstOrDefaultAsync(r => r.OrderId == orderId && r.Order.Batch.Product.SellerId == sellerId);
        if (review is null) return ServiceResult.Fail("Ulasan tidak ditemukan.");
        reply = string.IsNullOrWhiteSpace(reply) ? null : reply.Trim();
        if (reply?.Length > MaxReply) return ServiceResult.Fail($"Balasan maksimal {MaxReply} karakter.");

        var now = clock.GetUtcNow().UtcDateTime;
        if (reply is not null && review.Reply is null)
            db.Notify(review.Order.BuyerId, $"{review.Order.Batch.Product.Seller.DisplayShopName} membalas ulasanmu", reply, $"/pesanan/{orderId}", now);
        review.Reply = reply;
        review.RepliedAt = reply is null ? null : now;
        await db.SaveChangesAsync();
        return ServiceResult.Success(orderId);
    }
}
