using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Legits.Data;
using Legits.Services;
using Legits.ViewModels;

namespace Legits.Controllers;

/// <summary>Menu favorit dan toko yang diikuti.</summary>
[Authorize]
[Route("favorit")]
public class PicksController(AppDbContext db, PicksService picks, ShopService shops) : AppController
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var id = UserId;
        var now = Now;
        var menus = (await db.Favorites.Include(f => f.Product).ThenInclude(p => p.Seller).AsNoTracking()
            .Where(f => f.UserId == id && !f.Product.IsArchived).OrderByDescending(f => f.CreatedAt).ToListAsync())
            .Select(f => f.Product).ToList();
        var sellers = await db.Follows.Where(f => f.FollowerId == id).OrderByDescending(f => f.CreatedAt)
            .Select(f => f.Seller).AsNoTracking().ToListAsync();

        var menuIds = menus.Select(p => p.Id).ToList();
        var sellerIds = sellers.Select(s => s.Id).ToList();
        var running = await BatchService.Running(db.Batches, now).AsNoTracking().Where(b => menuIds.Contains(b.ProductId)).ToListAsync();
        var open = await BatchService.Running(db.Batches, now)
            .Where(b => sellerIds.Contains(b.Product.SellerId) && !b.Product.IsArchived && b.Reserved < b.Quota)
            .GroupBy(b => b.Product.SellerId).Select(g => new { g.Key, Count = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.Count);
        var shopSales = await shops.GetShopSalesAsync(sellerIds);
        var batches = running.GroupBy(b => b.ProductId).ToDictionary(g => g.Key, g => g.First());

        return View(new PicksVm
        {
            Menus = menus.OrderByDescending(p => batches.ContainsKey(p.Id)).ToList(),
            Batches = batches,
            Sales = await shops.GetMenuSalesAsync(menuIds),
            Shops = sellers.Select(s => new ShopTileVm(s, open.GetValueOrDefault(s.Id), shopSales[s.Id])).ToList(),
            Now = now
        });
    }

    [HttpPost("menu/{id:int}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Menu(int id, bool on, string? returnUrl) =>
        Done(await picks.SetFavoriteAsync(UserId, id, on), on ? "Menu disimpan ke favorit." : "Menu dihapus dari favorit.", on, returnUrl);

    [HttpPost("toko/{id}"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Shop(string id, bool on, string? returnUrl) =>
        Done(await picks.SetFollowAsync(UserId, id, on), on ? "Toko diikuti. Kamu dikabari saat ada PO baru." : "Kamu berhenti mengikuti toko ini.", on, returnUrl);

    // Tombol hati mengirim lewat fetch. Tanpa JavaScript, form biasa yang dipakai.
    private IActionResult Done(ServiceResult result, string message, bool on, string? returnUrl)
    {
        if (Request.Headers.XRequestedWith == "XMLHttpRequest")
            return result.Ok ? Json(new { on, message }) : BadRequest(new { message = result.Error });
        Toast(result.Ok ? message : result.Error!, result.Ok ? "success" : "error");
        return BackTo(returnUrl, "/favorit");
    }
}
