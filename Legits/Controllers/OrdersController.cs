using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Legits.Data;
using Legits.Models;
using Legits.Services;
using Legits.ViewModels;

namespace Legits.Controllers;

[Authorize]
[Route("pesanan")]
public class OrdersController(AppDbContext db, OrderService orders, ReviewService reviews, ImageService images) : AppController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? tab)
    {
        var id = UserId;
        var mine = db.Orders.Where(o => o.BuyerId == id);
        var vm = new MyOrdersVm
        {
            Tab = tab is "selesai" or "batal" ? tab : "aktif",
            Now = Now,
            ActiveCount = await mine.CountAsync(o => o.Status != OrderStatus.Completed && o.Status != OrderStatus.Cancelled),
            DoneCount = await mine.CountAsync(o => o.Status == OrderStatus.Completed),
            CancelledCount = await mine.CountAsync(o => o.Status == OrderStatus.Cancelled)
        };

        var q = mine.Include(o => o.Batch).ThenInclude(b => b.Product).ThenInclude(p => p.Seller)
            .Include(o => o.Review).AsNoTracking();
        q = vm.Tab switch
        {
            "selesai" => q.Where(o => o.Status == OrderStatus.Completed).OrderByDescending(o => o.Batch.PickupStartAt),
            "batal" => q.Where(o => o.Status == OrderStatus.Cancelled).OrderByDescending(o => o.UpdatedAt),
            _ => q.Where(o => o.Status != OrderStatus.Completed && o.Status != OrderStatus.Cancelled).OrderBy(o => o.Batch.PickupStartAt)
        };
        vm.Orders = await q.Take(100).ToListAsync();
        return View(vm);
    }

    /// <summary>Tautan tetap ke satu pesanan: membuka tab yang sesuai dengan statusnya sekarang.</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Find(int id)
    {
        var order = await LoadMine(id);
        if (order is null) return NotFound();
        var tab = order.Status switch { OrderStatus.Completed => "?tab=selesai", OrderStatus.Cancelled => "?tab=batal", _ => "" };
        return Redirect($"/pesanan{tab}#order-{id}");
    }

    [HttpPost("pesan"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(OrderFormVm form)
    {
        var batch = await db.Batches.AsNoTracking().FirstOrDefaultAsync(b => b.Id == form.BatchId);
        if (batch is null) return NotFound();

        if (!ModelState.IsValid)
        {
            Toast(ModelState.Values.SelectMany(v => v.Errors).First().ErrorMessage, "error");
            return Redirect($"/menu/{batch.ProductId}");
        }

        var result = await orders.PlaceAsync(form.BatchId, UserId, form.Quantity, form.Note);
        if (!result.Ok)
        {
            Toast(result.Error!, "error");
            return Redirect($"/menu/{batch.ProductId}");
        }
        Toast("Pesanan masuk! Tunggu konfirmasi penjual, ya. 🍱");
        return Redirect($"/pesanan#order-{result.Id}");
    }

    [HttpGet("{id:int}/ubah")]
    public async Task<IActionResult> Edit(int id)
    {
        var order = await LoadMine(id);
        if (order is null) return NotFound();
        if (!order.BuyerCanEdit(Now))
        {
            Toast("Pesanan ini sudah tidak bisa diubah.", "error");
            return RedirectToAction(nameof(Index));
        }
        ViewBag.Order = order;
        return View(new OrderFormVm
        {
            OrderId = order.Id, BatchId = order.BatchId, Quantity = order.Quantity,
            Note = order.Note
        });
    }

    [HttpPost("{id:int}/ubah"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, OrderFormVm form)
    {
        var order = await LoadMine(id);
        if (order is null) return NotFound();
        if (!ModelState.IsValid)
        {
            ViewBag.Order = order;
            return View(form);
        }
        var result = await orders.UpdateByBuyerAsync(id, UserId, form.Quantity, form.Note);
        if (!result.Ok)
        {
            ModelState.AddModelError("", result.Error!);
            ViewBag.Order = await LoadMine(id);
            return View(form);
        }
        Toast("Pesanan diperbarui.");
        return Redirect($"/pesanan#order-{id}");
    }

    [HttpPost("{id:int}/batal"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        var result = await orders.CancelByBuyerAsync(id, UserId);
        Toast(result.Ok ? "Pesanan dibatalkan." : result.Error!, result.Ok ? "info" : "error");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("{id:int}/ulasan")]
    public async Task<IActionResult> Review(int id)
    {
        var order = await LoadMine(id);
        if (order is null) return NotFound();
        if (order.Status != OrderStatus.Completed)
        {
            Toast("Ulasan bisa ditulis setelah pesanan selesai.", "error");
            return RedirectToAction(nameof(Index));
        }
        return View(new ReviewFormVm
        {
            OrderId = id, Order = order, IsEdit = order.Review is not null,
            Rating = order.Review?.Rating ?? 0, Comment = order.Review?.Comment
        });
    }

    [HttpPost("{id:int}/ulasan"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Review(int id, ReviewFormVm vm)
    {
        var order = await LoadMine(id);
        if (order is null) return NotFound();
        if (ModelState.IsValid)
        {
            var result = await reviews.SaveAsync(id, UserId, vm.Rating, vm.Comment);
            if (result.Ok)
            {
                Toast("Makasih ulasannya!");
                return RedirectToAction(nameof(Index), new { tab = "selesai" });
            }
            ModelState.AddModelError("", result.Error!);
        }
        vm.OrderId = id; vm.Order = order; vm.IsEdit = order.Review is not null;
        return View(vm);
    }

    [HttpPost("{id:int}/ulasan/hapus"), ValidateAntiForgeryToken]
    public async Task<IActionResult> DeleteReview(int id)
    {
        var review = await db.Reviews.FirstOrDefaultAsync(r => r.OrderId == id && r.Order.BuyerId == UserId);
        if (review is null) return NotFound();
        db.Reviews.Remove(review);
        await db.SaveChangesAsync();
        Toast("Ulasan dihapus.", "info");
        return RedirectToAction(nameof(Index), new { tab = "selesai" });
    }

    private Task<Order?> LoadMine(int id) =>
        db.Orders.Include(o => o.Batch).ThenInclude(b => b.Product).ThenInclude(p => p.Seller)
            .Include(o => o.Review).AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == id && o.BuyerId == UserId);
}
