using Microsoft.EntityFrameworkCore;
using Legits.Data;
using Legits.Models;

namespace Legits.Services;

/// <summary>
/// Membuka PO baru untuk menu contoh yang PO-nya sudah tutup, supaya situs demo selalu bisa dipakai memesan.
/// Hanya menu milik akun contoh (@legits.test) yang sudah pernah punya PO; menu pengguna lain tidak disentuh.
/// </summary>
public static class DemoBatches
{
    public static async Task<int> RefreshAsync(AppDbContext db, DateTime now)
    {
        var products = await db.Products
            .Where(p => !p.IsArchived && p.Seller.Email!.EndsWith("@legits.test")
                        && p.Batches.Any() && !p.Batches.Any(b => !b.IsCancelled && b.OrderCloseAt > now))
            .Select(p => new { p.Id, Last = p.Batches.OrderByDescending(b => b.OrderCloseAt).First() })
            .ToListAsync();

        foreach (var p in products)
        {
            // Jam tutup disebar 6 sampai 71 jam ke depan supaya filter hari di halaman menu tetap terisi.
            var close = now.AddHours(6 + p.Id * 7 % 66);
            close = new DateTime(close.Year, close.Month, close.Day, close.Hour, 0, 0, DateTimeKind.Utc);
            var pickup = DbInitializer.DaytimePickup(close.AddHours(1), past: false, now);
            if (close >= pickup) close = pickup.AddHours(-1);
            db.Batches.Add(new Batch
            {
                ProductId = p.Id, Quota = p.Last.Quota,
                OrderCloseAt = close, PickupStartAt = pickup, PickupEndAt = pickup.AddHours(1.5),
                PickupLocation = p.Last.PickupLocation, Note = p.Last.Note, CreatedAt = now
            });
        }
        await db.SaveChangesAsync();
        return products.Count;
    }
}

/// <summary>
/// Menjalankan <see cref="DemoBatches"/> saat ada pengunjung, paling sering tiap 15 menit. Sengaja bukan timer:
/// database gratis Azure hanya berhenti memakai jatahnya kalau tidak ada yang menghubunginya.
/// </summary>
public class DemoBatchRefresher(IServiceScopeFactory scopes, TimeProvider clock, ILogger<DemoBatchRefresher> log)
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private DateTime _next;

    public async Task RunIfDueAsync()
    {
        var now = clock.GetUtcNow().UtcDateTime;
        if (now < _next || !await _gate.WaitAsync(0)) return;
        try
        {
            if (now < _next) return;
            using var scope = scopes.CreateScope();
            var opened = await DemoBatches.RefreshAsync(scope.ServiceProvider.GetRequiredService<AppDbContext>(), now);
            if (opened > 0) log.LogInformation("Membuka {Count} PO contoh baru.", opened);
            _next = now.AddMinutes(15);
        }
        catch (Exception ex)
        {
            log.LogError(ex, "Gagal membuka PO contoh");
        }
        finally
        {
            _gate.Release();
        }
    }
}
