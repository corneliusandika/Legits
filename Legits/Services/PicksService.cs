using Microsoft.EntityFrameworkCore;
using Legits.Data;
using Legits.Models;

namespace Legits.Services;

/// <summary>Toko yang diikuti dan menu favorit.</summary>
public class PicksService(AppDbContext db, TimeProvider clock)
{
    private HashSet<int>? _favorites;

    /// <summary>Id menu favorit. Dimuat sekali per request, karena dipakai oleh setiap kartu menu.</summary>
    public async Task<HashSet<int>> FavoriteIdsAsync(string? userId)
    {
        if (userId is null) return [];
        return _favorites ??= (await db.Favorites.Where(f => f.UserId == userId).Select(f => f.ProductId).ToListAsync()).ToHashSet();
    }

    public async Task<HashSet<string>> FollowedIdsAsync(string? userId) =>
        userId is null ? [] : (await db.Follows.Where(f => f.FollowerId == userId).Select(f => f.SellerId).ToListAsync()).ToHashSet();

    public async Task<ServiceResult> SetFavoriteAsync(string userId, int productId, bool on)
    {
        if (!on)
        {
            await db.Favorites.Where(f => f.UserId == userId && f.ProductId == productId).ExecuteDeleteAsync();
            return ServiceResult.Success();
        }
        var sellerId = await db.Products.Where(p => p.Id == productId).Select(p => p.SellerId).FirstOrDefaultAsync();
        if (sellerId is null) return ServiceResult.Fail("Menu tidak ditemukan.");
        if (sellerId == userId) return ServiceResult.Fail("Ini menu milikmu sendiri.");
        if (await db.Favorites.AnyAsync(f => f.UserId == userId && f.ProductId == productId)) return ServiceResult.Success();
        db.Favorites.Add(new Favorite { UserId = userId, ProductId = productId, CreatedAt = clock.GetUtcNow().UtcDateTime });
        return await SaveOnceAsync();
    }

    public async Task<ServiceResult> SetFollowAsync(string userId, string sellerId, bool on)
    {
        if (!on)
        {
            await db.Follows.Where(f => f.FollowerId == userId && f.SellerId == sellerId).ExecuteDeleteAsync();
            return ServiceResult.Success();
        }
        if (sellerId == userId) return ServiceResult.Fail("Ini tokomu sendiri.");
        if (!await db.Users.AnyAsync(u => u.Id == sellerId)) return ServiceResult.Fail("Toko tidak ditemukan.");
        if (await db.Follows.AnyAsync(f => f.FollowerId == userId && f.SellerId == sellerId)) return ServiceResult.Success();
        db.Follows.Add(new Follow { FollowerId = userId, SellerId = sellerId, CreatedAt = clock.GetUtcNow().UtcDateTime });
        return await SaveOnceAsync();
    }

    /// <summary>Klik ganda bisa mengirim dua permintaan bersamaan. Yang kedua ditolak primary key, dan hasilnya tetap sama.</summary>
    private async Task<ServiceResult> SaveOnceAsync()
    {
        try { await db.SaveChangesAsync(); }
        catch (DbUpdateException) { db.ChangeTracker.Clear(); }
        return ServiceResult.Success();
    }
}
