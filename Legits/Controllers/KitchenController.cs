using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Legits.Data;
using Legits.Models;
using Legits.Services;
using Legits.ViewModels;

namespace Legits.Controllers;

/// <summary>"Dapur": dashboard penjual.</summary>
[Authorize]
[Route("dapur")]
public class KitchenController(AppDbContext db, ShopService shops, ReviewService reviews) : AppController
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var id = UserId;
        var now = Now;
        var seller = await db.Users.AsNoTracking().FirstAsync(u => u.Id == id);
        var myOrders = db.Orders.Where(o => o.Batch.Product.SellerId == id);

        var batches = await db.Batches.Include(b => b.Product).Include(b => b.Orders).AsNoTracking()
            .Where(b => b.Product.SellerId == id && !b.IsCancelled &&
                        (b.OrderCloseAt > now || b.Orders.Any(o => o.Status == OrderStatus.Pending || o.Status == OrderStatus.Confirmed || o.Status == OrderStatus.Ready)))
            .OrderBy(b => b.OrderCloseAt).Take(8).ToListAsync();

        var weekAgo = now.AddDays(-7);
        return View(new KitchenDashboardVm
        {
            Seller = seller,
            Followers = await db.Follows.CountAsync(f => f.SellerId == id),
            UnansweredReviews = await db.Reviews.CountAsync(r => r.Order.Batch.Product.SellerId == id && r.Reply == null),
            Stats = await shops.GetStatsAsync(id),
            RunningBatches = await BatchService.Running(db.Batches, now).CountAsync(b => b.Product.SellerId == id),
            OrdersToProcess = await myOrders.CountAsync(o => o.Status == OrderStatus.Pending || o.Status == OrderStatus.Confirmed || o.Status == OrderStatus.Ready),
            PaidRevenue7d = await myOrders.Where(o => o.IsPaid && o.Status != OrderStatus.Cancelled && o.UpdatedAt >= weekAgo)
                .SumAsync(o => (int?)(o.Quantity * o.UnitPrice)) ?? 0,
            ProductCount = await db.Products.CountAsync(p => p.SellerId == id && !p.IsArchived),
            PickupPointCount = await db.PickupPoints.CountAsync(p => p.SellerId == id),
            Batches = batches,
            LatestOrders = await myOrders.Include(o => o.Buyer).Include(o => o.Batch).ThenInclude(b => b.Product).AsNoTracking()
                .OrderByDescending(o => o.CreatedAt).Take(6).ToListAsync()
        });
    }

    [HttpGet("ulasan")]
    public async Task<IActionResult> Reviews(string? tab)
    {
        var id = UserId;
        var mine = db.Reviews.Where(r => r.Order.Batch.Product.SellerId == id);
        var unanswered = tab == "belum-dibalas";
        ViewBag.Unanswered = unanswered;
        ViewBag.UnansweredCount = await mine.CountAsync(r => r.Reply == null);
        ViewBag.AllCount = await mine.CountAsync();
        return View(await mine.Where(r => !unanswered || r.Reply == null)
            .Include(r => r.Order).ThenInclude(o => o.Buyer)
            .Include(r => r.Order).ThenInclude(o => o.Batch).ThenInclude(b => b.Product).AsNoTracking()
            .OrderByDescending(r => r.CreatedAt).Take(100).ToListAsync());
    }

    [HttpPost("ulasan/{orderId:int}/balas"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Reply(int orderId, string? reply)
    {
        var r = await reviews.ReplyAsync(orderId, UserId, reply);
        Toast(r.Ok ? (string.IsNullOrWhiteSpace(reply) ? "Balasan dihapus." : "Balasan tersimpan.") : r.Error!, r.Ok ? "success" : "error");
        return Redirect($"/dapur/ulasan#ulasan-{orderId}");
    }
}
