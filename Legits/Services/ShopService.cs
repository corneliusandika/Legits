using Microsoft.EntityFrameworkCore;
using Legits.Data;
using Legits.Models;
using Legits.ViewModels;

namespace Legits.Services;

public record ShopBadge(string Label, string Icon, string Tone);

public record ShopStats(double? Rating, int ReviewCount, int PortionsSold, int SoldOutBatches, IReadOnlyList<ShopBadge> Badges);

public class ShopService(AppDbContext db, TimeProvider clock)
{
    /// <summary>Rating dan porsi terjual per menu.</summary>
    public async Task<Dictionary<int, SalesVm>> GetMenuSalesAsync(IEnumerable<int> productIds)
    {
        var ids = productIds.Distinct().ToList();
        var ratings = await db.Reviews.Where(r => ids.Contains(r.Order.Batch.ProductId))
            .GroupBy(r => r.Order.Batch.ProductId)
            .Select(g => new { g.Key, Average = g.Average(r => (double)r.Rating), Count = g.Count() }).ToDictionaryAsync(x => x.Key);
        var sold = await db.Orders.Where(o => ids.Contains(o.Batch.ProductId) && o.Status == OrderStatus.Completed)
            .GroupBy(o => o.Batch.ProductId)
            .Select(g => new { g.Key, Sold = g.Sum(o => o.Quantity) }).ToDictionaryAsync(x => x.Key, x => x.Sold);
        return ids.ToDictionary(id => id, id => new SalesVm(
            ratings.GetValueOrDefault(id)?.Average, ratings.GetValueOrDefault(id)?.Count ?? 0, sold.GetValueOrDefault(id)));
    }

    /// <summary>Rating dan porsi terjual per toko.</summary>
    public async Task<Dictionary<string, SalesVm>> GetShopSalesAsync(IEnumerable<string> sellerIds)
    {
        var ids = sellerIds.Distinct().ToList();
        var ratings = await db.Reviews.Where(r => ids.Contains(r.Order.Batch.Product.SellerId))
            .GroupBy(r => r.Order.Batch.Product.SellerId)
            .Select(g => new { g.Key, Average = g.Average(r => (double)r.Rating), Count = g.Count() }).ToDictionaryAsync(x => x.Key);
        var sold = await db.Orders.Where(o => ids.Contains(o.Batch.Product.SellerId) && o.Status == OrderStatus.Completed)
            .GroupBy(o => o.Batch.Product.SellerId)
            .Select(g => new { g.Key, Sold = g.Sum(o => o.Quantity) }).ToDictionaryAsync(x => x.Key, x => x.Sold);
        return ids.ToDictionary(id => id, id => new SalesVm(
            ratings.GetValueOrDefault(id)?.Average, ratings.GetValueOrDefault(id)?.Count ?? 0, sold.GetValueOrDefault(id)));
    }

    public async Task<ShopStats> GetStatsAsync(string sellerId)
    {
        var ratings = await db.Reviews
            .Where(r => r.Order.Batch.Product.SellerId == sellerId)
            .Select(r => r.Rating).ToListAsync();

        var sold = await db.Orders
            .Where(o => o.Batch.Product.SellerId == sellerId && o.Status == OrderStatus.Completed)
            .SumAsync(o => (int?)o.Quantity) ?? 0;

        var soldOut = await db.Batches
            .CountAsync(b => b.Product.SellerId == sellerId && !b.IsCancelled && b.Reserved >= b.Quota);

        var createdAt = await db.Users.Where(u => u.Id == sellerId).Select(u => u.CreatedAt).FirstAsync();

        double? rating = ratings.Count > 0 ? Math.Round(ratings.Average(), 1) : null;
        var badges = new List<ShopBadge>();
        if (ratings.Count >= 3 && rating >= 4.5) badges.Add(new("Bintang 4,5+", "star", "gold"));
        if (sold >= 50) badges.Add(new("Laris", "flame", "chili"));
        if (soldOut >= 3) badges.Add(new("Sering habis", "bolt", "mint"));
        if (clock.GetUtcNow().UtcDateTime - createdAt < TimeSpan.FromDays(14)) badges.Add(new("Penjual baru", "sprout", "leaf"));

        return new ShopStats(rating, ratings.Count, sold, soldOut, badges);
    }
}
