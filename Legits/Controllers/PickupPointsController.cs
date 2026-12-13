using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Legits.Data;
using Legits.Models;
using Legits.ViewModels;

namespace Legits.Controllers;

[Authorize]
[Route("dapur/titik-ambil")]
public class PickupPointsController(AppDbContext db) : AppController
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        ViewBag.Points = await db.PickupPoints.AsNoTracking()
            .Where(p => p.SellerId == UserId).OrderBy(p => p.Name).ToListAsync();
        return View(new PickupPointFormVm());
    }

    [HttpPost(""), ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(PickupPointFormVm vm)
    {
        if (await db.PickupPoints.AnyAsync(p => p.SellerId == UserId && p.Name == vm.Name.Trim()))
            ModelState.AddModelError(nameof(vm.Name), "Titik ambil dengan nama ini sudah ada.");
        if (!ModelState.IsValid)
        {
            ViewBag.Points = await db.PickupPoints.AsNoTracking()
                .Where(p => p.SellerId == UserId).OrderBy(p => p.Name).ToListAsync();
            return View(nameof(Index), vm);
        }
        db.PickupPoints.Add(new PickupPoint
        {
            SellerId = UserId,
            Name = vm.Name.Trim(),
            Notes = string.IsNullOrWhiteSpace(vm.Notes) ? null : vm.Notes.Trim(),
            CreatedAt = Now
        });
        await db.SaveChangesAsync();
        Toast("Titik ambil ditambahkan. 📍");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("{id:int}/ubah")]
    public async Task<IActionResult> Edit(int id)
    {
        var p = await Mine(id);
        if (p is null) return NotFound();
        return View(new PickupPointFormVm { Id = p.Id, Name = p.Name, Notes = p.Notes });
    }

    [HttpPost("{id:int}/ubah"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(int id, PickupPointFormVm vm)
    {
        var p = await Mine(id);
        if (p is null) return NotFound();
        vm.Id = id;
        if (await db.PickupPoints.AnyAsync(x => x.SellerId == UserId && x.Id != id && x.Name == vm.Name.Trim()))
            ModelState.AddModelError(nameof(vm.Name), "Titik ambil dengan nama ini sudah ada.");
        if (!ModelState.IsValid) return View(vm);

        p.Name = vm.Name.Trim();
        p.Notes = string.IsNullOrWhiteSpace(vm.Notes) ? null : vm.Notes.Trim();
        await db.SaveChangesAsync();
        Toast("Titik ambil diperbarui.");
        return RedirectToAction(nameof(Index));
    }

    [HttpPost("{id:int}/hapus"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(int id)
    {
        var p = await Mine(id);
        if (p is null) return NotFound();
        db.PickupPoints.Remove(p);
        await db.SaveChangesAsync();
        Toast($"{p.Name} dihapus. PO lama tetap menyimpan lokasinya.", "info");
        return RedirectToAction(nameof(Index));
    }

    private Task<PickupPoint?> Mine(int id) => db.PickupPoints.FirstOrDefaultAsync(p => p.Id == id && p.SellerId == UserId);
}
