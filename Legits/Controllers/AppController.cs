using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Legits.Data;

namespace Legits.Controllers;

public abstract class AppController : Controller
{
    protected string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)
        ?? throw new InvalidOperationException("Belum login.");

    protected string? UserIdOrNull => User.FindFirstValue(ClaimTypes.NameIdentifier);

    protected DateTime Now => HttpContext.RequestServices.GetRequiredService<TimeProvider>().GetUtcNow().UtcDateTime;

    /// <summary>Pesan singkat yang muncul sekali di halaman berikutnya.</summary>
    protected void Toast(string message, string tone = "success")
    {
        TempData["toast"] = message;
        TempData["toastTone"] = tone;
    }

    /// <summary>Foto pribadi (QRIS, bukti transfer): tidak disimpan di cache mana pun.</summary>
    protected async Task<IActionResult> PrivateImage(AppDbContext db, Guid? id)
    {
        var img = id is null ? null : await db.Images.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id);
        if (img is null) return NotFound();
        Response.Headers.CacheControl = "private, no-store";
        return File(img.Data, img.ContentType);
    }

    protected IActionResult BackTo(string? returnUrl, string fallback) =>
        !string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? LocalRedirect(returnUrl) : Redirect(fallback);
}
