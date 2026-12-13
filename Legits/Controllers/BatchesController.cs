using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Legits.Data;
using Legits.Infrastructure;
using Legits.Models;
using Legits.Services;
using Legits.ViewModels;

namespace Legits.Controllers;

/// <summary>Sesi PO milik penjual dan pengelolaan pesanan yang masuk.</summary>
[Authorize]
[Route("dapur/po")]
public class BatchesController(AppDbContext db, BatchService batches, OrderService orders) : AppController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? tab)
    {
        var id = UserId;
        var now = Now;
        var mine = db.Batches.Include(b => b.Product).Include(b => b.Orders).AsNoTracking()
            .Where(b => b.Product.SellerId == id);
        ViewBag.Tab = tab == "riwayat" ? "riwayat" : "berjalan";
        ViewBag.Now = now;
        ViewBag.RunningProducts = (await mine.Where(b => !b.IsCancelled && b.OrderCloseAt > now).Select(b => b.ProductId).ToListAsync()).ToHashSet();
        ViewBag.RunningCount = await mine.CountAsync(b => !b.IsCancelled && b.OrderCloseAt > now);
        ViewBag.HistoryCount = await mine.CountAsync(b => b.IsCancelled || b.OrderCloseAt <= now);
        var list = ViewBag.Tab == "riwayat"
            ? await mine.Where(b => b.IsCancelled || b.OrderCloseAt <= now).OrderByDescending(b => b.OrderCloseAt).Take(60).ToListAsync()
            : await mine.Where(b => !b.IsCancelled && b.OrderCloseAt > now).OrderBy(b => b.OrderCloseAt).ToListAsync();
        return View(list);
    }

    /// <summary>Formulir PO baru. Kalau menunya pernah punya PO, isinya disalin dari PO terakhir (atau PO <paramref name="dari"/>).</summary>
    [HttpGet("baru"), ItsSellerOnly]
    public async Task<IActionResult> Create(int? produk, int? dari)
    {
        var now = Now;
        var old = dari is null && produk is null ? null : await db.Batches.AsNoTracking()
            .Where(b => b.Product.SellerId == UserId && !b.Product.IsArchived && (dari != null ? b.Id == dari : b.ProductId == produk))
            .OrderByDescending(b => b.OrderCloseAt).FirstOrDefaultAsync();
        if (dari is not null && old is null) return NotFound();
        produk = old?.ProductId ?? produk;

        var running = await BatchService.Running(db.Batches, now)
            .Where(b => b.ProductId == produk && b.Product.SellerId == UserId).Select(b => (int?)b.Id).FirstOrDefaultAsync();
        if (running is not null)
        {
            Toast("Menu ini masih punya PO yang berjalan.", "info");
            return Redirect($"/dapur/po/{running}");
        }

        var closeAt = RoundUp(now.AddHours(3));
        var vm = new BatchFormVm
        {
            ProductId = produk,
            Quota = 20,
            OrderCloseAt = Wib.ToWib(closeAt),
            PickupStartAt = Wib.ToWib(closeAt.AddHours(1)),
            PickupEndAt = Wib.ToWib(closeAt.AddHours(2))
        };
        await FillOptions(vm);
        if (vm.Products.Count == 0)
        {
            Toast("Tambahkan produk dulu sebelum membuka PO.", "info");
            return Redirect("/dapur/produk/baru");
        }
        vm.PickupLocation = vm.PickupPoints.FirstOrDefault()?.Name ?? "";
        if (old is not null)
        {
            var (close, start, end) = BatchService.NextSchedule(old, now);
            (vm.OrderCloseAt, vm.PickupStartAt, vm.PickupEndAt) = (Wib.ToWib(close), Wib.ToWib(start), Wib.ToWib(end));
            (vm.Quota, vm.PickupLocation, vm.Note) = (old.Quota, old.PickupLocation, old.Note);
            vm.CopiedFrom = old.OrderCloseAt;
        }
        return View("Form", vm);
    }

    [HttpPost("baru"), ValidateAntiForgeryToken, ItsSellerOnly]
    public async Task<IActionResult> Create(BatchFormVm vm)
    {
        if (!ModelState.IsValid)
        {
            await FillOptions(vm);
            return View("Form", vm);
        }
        var result = await batches.CreateAsync(UserId, ToInput(vm));
        if (!result.Ok)
        {
            ModelState.AddModelError("", result.Error!);
            await FillOptions(vm);
            return View("Form", vm);
        }
        Toast("PO dibuka! Bagikan link menunya ke teman-temanmu. 📣");
        return Redirect($"/dapur/po/{result.Id}");
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var batch = await db.Batches.Include(b => b.Product)
            .Include(b => b.Orders).ThenInclude(o => o.Buyer)
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == id && b.Product.SellerId == UserId);
        if (batch is null) return NotFound();
        var now = Now;
        ViewBag.Now = now;
        ViewBag.CanReopen = !batch.Product.IsArchived && !await BatchService.Running(db.Batches, now).AnyAsync(b => b.ProductId == batch.ProductId);
        return View(batch);
    }

    [HttpGet("{id:int}/daftar-ambil")]
    public async Task<IActionResult> PickupList(int id)
    {
        var batch = await db.Batches.Include(b => b.Product).ThenInclude(p => p.Seller)
            .Include(b => b.Orders.Where(o => o.Status != OrderStatus.Cancelled)).ThenInclude(o => o.Buyer)
            .AsNoTracking()
            .FirstOrDefaultAsync(b => b.Id == id && b.Product.SellerId == UserId);
        if (batch is null) return NotFound();
        return View(batch);
    }

    [HttpGet("{id:int}/ubah")]
    public async Task<IActionResult> Edit(int id)
    {
        var b = await db.Batches.Include(x => x.Product).AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && x.Product.SellerId == UserId);
        if (b is null) return NotFound();
        if (b.IsCancelled)
        {
            Toast("PO yang dibatalkan tidak bisa diubah.", "error");
            return Redirect($"/dapur/po/{id}");
        }
        var vm = new BatchFormVm
        {
            Id = b.Id, ProductId = b.ProductId, ProductName = b.Product.Name, Quota = b.Quota, Reserved = b.Reserved,
            OrderCloseAt = Wib.ToWib(b.OrderCloseAt), PickupStartAt = Wib.ToWib(b.PickupStartAt),
            PickupEndAt = Wib.ToWib(b.PickupEndAt), PickupLocation = b.PickupLocation, Note = b.Note
        };
        await FillOptions(vm);
        return View("Form", vm);
    }

    [HttpPost("{id:int}/ubah"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, BatchFormVm vm)
    {
        var b = await db.Batches.Include(x => x.Product).AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == id && x.Product.SellerId == UserId);
        if (b is null) return NotFound();
        vm.Id = id;
        vm.ProductId = b.ProductId;
        vm.ProductName = b.Product.Name;
        vm.Reserved = b.Reserved;
        ModelState.Remove(nameof(vm.ProductId));

        if (ModelState.IsValid)
        {
            var result = await batches.UpdateAsync(id, UserId, ToInput(vm));
            if (result.Ok)
            {
                Toast("PO diperbarui.");
                return Redirect($"/dapur/po/{id}");
            }
            ModelState.AddModelError("", result.Error!);
        }
        await FillOptions(vm);
        return View("Form", vm);
    }

    [HttpPost("{id:int}/tutup"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Close(int id)
    {
        var r = await batches.CloseNowAsync(id, UserId);
        Toast(r.Ok ? "PO ditutup. Saatnya masak! 🍳" : r.Error!, r.Ok ? "success" : "error");
        return Redirect($"/dapur/po/{id}");
    }

    [HttpPost("{id:int}/batal"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Cancel(int id)
    {
        var r = await batches.CancelAsync(id, UserId);
        Toast(r.Ok ? "PO dibatalkan. Semua pesanan aktif ikut dibatalkan." : r.Error!, r.Ok ? "info" : "error");
        return Redirect($"/dapur/po/{id}");
    }

    [HttpPost("{id:int}/hapus"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var r = await batches.DeleteAsync(id, UserId);
        if (!r.Ok)
        {
            Toast(r.Error!, "error");
            return Redirect($"/dapur/po/{id}");
        }
        Toast("PO dihapus.", "info");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("pesanan/{orderId:int}/status"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SetStatus(int orderId, OrderStatus status, string? returnUrl, int? code)
    {
        var r = await orders.SetStatusBySellerAsync(orderId, UserId, status, code);
        Toast(r.Ok ? StatusToast(status) : r.Error!, r.Ok ? "success" : "error");
        return BackTo(returnUrl, "/dapur");
    }

    [HttpPost("pesanan/{orderId:int}/lunas"), ValidateAntiForgeryToken]
    public async Task<IActionResult> SetPaid(int orderId, bool paid, string? returnUrl)
    {
        var r = await orders.SetPaidBySellerAsync(orderId, UserId, paid);
        Toast(r.Ok ? (paid ? "Ditandai lunas. 💸" : "Tanda lunas dihapus.") : r.Error!, r.Ok ? "success" : "error");
        return BackTo(returnUrl, "/dapur");
    }

    private static string StatusToast(OrderStatus s) => s switch
    {
        OrderStatus.Confirmed => "Pesanan dikonfirmasi.",
        OrderStatus.Ready => "Pesanan ditandai siap diambil. 🛍️",
        OrderStatus.Completed => "Pesanan selesai. Mantap! ✅",
        OrderStatus.Cancelled => "Pesanan dibatalkan.",
        _ => "Status diperbarui."
    };

    private static BatchInput ToInput(BatchFormVm vm) => new(
        vm.ProductId!.Value, vm.Quota!.Value,
        Wib.ToUtc(vm.OrderCloseAt!.Value), Wib.ToUtc(vm.PickupStartAt!.Value), Wib.ToUtc(vm.PickupEndAt!.Value),
        vm.PickupLocation, vm.Note);

    private async Task FillOptions(BatchFormVm vm)
    {
        var id = UserId;
        var now = Now;
        vm.Products = await db.Products.Where(p => p.SellerId == id && !p.IsArchived).OrderBy(p => p.Name)
            .Select(p => new ProductOption(p.Id, p.Name, p.Price, p.Batches.Any(b => !b.IsCancelled && b.OrderCloseAt > now)))
            .ToListAsync();
        vm.PickupPoints = await db.PickupPoints.AsNoTracking().Where(p => p.SellerId == id).OrderBy(p => p.Name).ToListAsync();
    }

    private static DateTime RoundUp(DateTime t)
    {
        var r = new DateTime(t.Year, t.Month, t.Day, t.Hour, 0, 0, DateTimeKind.Utc);
        return t.Minute == 0 ? r : r.AddHours(1);
    }
}
