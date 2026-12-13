using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Legits.Data;

namespace Legits.Controllers;

[Authorize]
[Route("notifikasi")]
public class NotificationsController(AppDbContext db) : AppController
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var id = UserId;
        ViewBag.Now = Now;
        return View(await db.Notifications.AsNoTracking().Where(n => n.UserId == id)
            .OrderByDescending(n => n.CreatedAt).ThenByDescending(n => n.Id).Take(60).ToListAsync());
    }

    /// <summary>Menandai dibaca, lalu membuka halaman yang dimaksud.</summary>
    [HttpGet("{id:int}")]
    public async Task<IActionResult> Open(int id)
    {
        var n = await db.Notifications.FirstOrDefaultAsync(x => x.Id == id && x.UserId == UserId);
        if (n is null) return NotFound();
        if (!n.IsRead)
        {
            n.IsRead = true;
            await db.SaveChangesAsync();
        }
        return BackTo(n.Url, "/notifikasi");
    }

    [HttpPost("dibaca"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ReadAll()
    {
        var id = UserId;
        await db.Notifications.Where(n => n.UserId == id && !n.IsRead).ExecuteUpdateAsync(s => s.SetProperty(n => n.IsRead, true));
        return RedirectToAction(nameof(Index));
    }
}
