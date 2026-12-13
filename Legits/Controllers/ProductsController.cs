using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Legits.Data;
using Legits.Infrastructure;
using Legits.Models;
using Legits.Services;
using Legits.ViewModels;

namespace Legits.Controllers;

[Authorize]
[Route("dapur/produk")]
public class ProductsController(AppDbContext db, ImageService images) : AppController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(bool arsip = false)
    {
        var id = UserId;
        var now = Now;
        ViewBag.ShowArchived = arsip;
        ViewBag.ArchivedCount = await db.Products.CountAsync(p => p.SellerId == id && p.IsArchived);
        ViewBag.Now = now;
        var products = await db.Products.AsNoTracking()
            .Include(p => p.Batches.Where(b => !b.IsCancelled && b.OrderCloseAt > now))
            .Where(p => p.SellerId == id && p.IsArchived == arsip)
            .OrderByDescending(p => p.UpdatedAt).ToListAsync();
        return View(products);
    }

    [HttpGet("baru"), ItsSellerOnly]
    public IActionResult Create() => View("Form", new ProductFormVm());

    [HttpPost("baru"), ValidateAntiForgeryToken, ItsSellerOnly]
    [RequestSizeLimit(4 * 1024 * 1024)]
    public async Task<IActionResult> Create(ProductFormVm vm)
    {
        ValidatePhoto(vm);
        if (!ModelState.IsValid) return View("Form", vm);

        var now = Now;
        var product = new Product
        {
            SellerId = UserId,
            Name = vm.Name.Trim(),
            Description = vm.Description.Trim(),
            Price = vm.Price!.Value,
            Category = vm.Category,
            CreatedAt = now,
            UpdatedAt = now
        };
        if (vm.Photo is { Length: > 0 })
            product.Image = await images.AddAsync(vm.Photo);
        db.Products.Add(product);
        await db.SaveChangesAsync();
        Toast($"{product.Name} siap dijual! Buka PO pertamanya sekarang. 🚀");
        return Redirect($"/dapur/po/baru?produk={product.Id}");
    }

    [HttpGet("{id:int}/ubah")]
    public async Task<IActionResult> Edit(int id)
    {
        var p = await Mine(id);
        if (p is null) return NotFound();
        return View("Form", new ProductFormVm
        {
            Id = p.Id, Name = p.Name, Description = p.Description, Price = p.Price,
            Category = p.Category, ExistingImageId = p.ImageId
        });
    }

    [HttpPost("{id:int}/ubah"), ValidateAntiForgeryToken]
    [RequestSizeLimit(4 * 1024 * 1024)]
    public async Task<IActionResult> Edit(int id, ProductFormVm vm)
    {
        var p = await Mine(id);
        if (p is null) return NotFound();
        vm.Id = id;
        vm.ExistingImageId = p.ImageId;
        ValidatePhoto(vm);
        if (!ModelState.IsValid) return View("Form", vm);

        p.Name = vm.Name.Trim();
        p.Description = vm.Description.Trim();
        p.Price = vm.Price!.Value;
        p.Category = vm.Category;
        p.UpdatedAt = Now;

        var oldImage = p.ImageId;
        if (vm.Photo is { Length: > 0 })
        {
            p.Image = await images.AddAsync(vm.Photo);
            images.Remove(oldImage);
        }
        else if (vm.RemovePhoto && oldImage is not null)
        {
            p.ImageId = null;
            images.Remove(oldImage);
        }

        await db.SaveChangesAsync();
        Toast("Perubahan produk tersimpan.");
        return RedirectToAction(nameof(Index));
    }

    /// <summary>Hapus produk. Produk yang pernah dipesan diarsipkan supaya riwayat pesanan tetap utuh.</summary>
    [HttpPost("{id:int}/hapus"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var p = await Mine(id);
        if (p is null) return NotFound();
        var now = Now;

        if (await BatchService.Running(db.Batches, now).AnyAsync(b => b.ProductId == id && b.Reserved > 0))
        {
            Toast("Produk ini masih punya PO berjalan yang sudah dipesan. Tutup atau batalkan PO-nya dulu.", "error");
            return RedirectToAction(nameof(Index));
        }

        if (await db.Orders.AnyAsync(o => o.Batch.ProductId == id))
        {
            // PO kosong yang masih berjalan ikut ditutup.
            await BatchService.Running(db.Batches, now).Where(b => b.ProductId == id)
                .ExecuteUpdateAsync(s => s.SetProperty(b => b.IsCancelled, true));
            p.IsArchived = true;
            p.UpdatedAt = now;
            await db.SaveChangesAsync();
            Toast($"{p.Name} diarsipkan karena sudah punya riwayat pesanan.", "info");
        }
        else
        {
            var imageId = p.ImageId;
            db.Products.Remove(p);
            images.Remove(imageId);
            await db.SaveChangesAsync();
            Toast($"{p.Name} dihapus.", "info");
        }
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:int}/aktifkan"), ValidateAntiForgeryToken, ItsSellerOnly]
    public async Task<IActionResult> Restore(int id)
    {
        var p = await Mine(id);
        if (p is null) return NotFound();
        p.IsArchived = false;
        p.UpdatedAt = Now;
        await db.SaveChangesAsync();
        Toast($"{p.Name} aktif lagi.");
        return RedirectToAction(nameof(Index));
    }

    private Task<Product?> Mine(int id) => db.Products.FirstOrDefaultAsync(p => p.Id == id && p.SellerId == UserId);

    private void ValidatePhoto(ProductFormVm vm)
    {
        var error = ImageService.Validate(vm.Photo);
        if (error is not null) ModelState.AddModelError(nameof(vm.Photo), error);
    }
}
