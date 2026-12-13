using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Legits.Data;
using Legits.Infrastructure;
using Legits.Models;

namespace Legits.Controllers;

[Authorize]
[Route("akun/verifikasi-its")]
public class ItsController(
    UserManager<AppUser> users, AppDbContext db, EmailSender mail,
    IWebHostEnvironment env, ILogger<ItsController> log) : AppController
{
    private const string Taken = "Email ITS ini sudah dipakai akun lain.";

    [HttpGet("")]
    public async Task<IActionResult> Index() => View(await Me());

    [HttpPost(""), ValidateAntiForgeryToken]
    public async Task<IActionResult> Send(string? itsEmail)
    {
        var u = await Me();
        if (u.IsItsVerified) return RedirectToAction(nameof(Index));

        var email = ItsEmail.Normalize(itsEmail);
        if (email is null) return Problem(u, "Pakai email ITS, yang berakhiran @student.its.ac.id atau @its.ac.id.");
        if (await db.Users.AnyAsync(x => x.ItsEmail == email)) return Problem(u, Taken);
        // Di komputer pengembang tautan boleh ditampilkan langsung; di server harus lewat email.
        if (!mail.IsConfigured && !env.IsDevelopment()) return Problem(u, "Pengiriman email belum diatur. Hubungi pengelola Legits.");

        var token = await users.GenerateUserTokenAsync(u, TokenOptions.DefaultProvider, Purpose(email));
        var path = $"/akun/verifikasi-its/konfirmasi?email={Uri.EscapeDataString(email)}&token={Uri.EscapeDataString(token)}";

        if (!mail.IsConfigured)
        {
            TempData["devLink"] = path;
            return RedirectToAction(nameof(Index));
        }
        try
        {
            await mail.SendAsync(email, "Verifikasi akun ITS di Legits",
                $"Halo {u.FirstName},\n\nBuka tautan ini sambil masuk ke akun Legits-mu, supaya bisa mulai jualan:\n{mail.BaseUrl}{path}\n\nBerlaku 24 jam. Kalau kamu tidak memintanya, abaikan saja.");
        }
        catch (System.Net.Mail.SmtpException ex)
        {
            log.LogError(ex, "Gagal mengirim email verifikasi ITS");
            return Problem(u, "Email gagal terkirim. Coba lagi sebentar.");
        }
        Toast($"Tautan verifikasi dikirim ke {email}. Cek kotak masuk dan spam.");
        return RedirectToAction(nameof(Index));
    }

    [HttpGet("konfirmasi")]
    public async Task<IActionResult> Confirm(string? email, string? token)
    {
        var u = await Me();
        if (u.IsItsVerified) return RedirectToAction(nameof(Index));

        var its = ItsEmail.Normalize(email);
        if (its is null || string.IsNullOrEmpty(token)
            || !await users.VerifyUserTokenAsync(u, TokenOptions.DefaultProvider, Purpose(its), token))
        {
            Toast("Tautan verifikasinya tidak berlaku. Minta tautan baru.", "error");
            return RedirectToAction(nameof(Index));
        }
        if (await db.Users.AnyAsync(x => x.ItsEmail == its))
        {
            Toast(Taken, "error");
            return RedirectToAction(nameof(Index));
        }
        u.ItsEmail = its;
        await users.UpdateAsync(u);
        Toast("Akun ITS terverifikasi. Kamu sudah bisa jualan. 🎓");
        return Redirect("/dapur");
    }

    private static string Purpose(string email) => "its:" + email;

    private async Task<AppUser> Me() => await users.GetUserAsync(User) ?? throw new InvalidOperationException();

    private ViewResult Problem(AppUser u, string message)
    {
        ModelState.AddModelError("itsEmail", message);
        return View(nameof(Index), u);
    }
}
