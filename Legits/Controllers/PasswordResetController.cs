using System.Net;
using System.Net.Mail;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Legits.Infrastructure;
using Legits.Models;
using Legits.ViewModels;

namespace Legits.Controllers;

[Route("akun")]
public class PasswordResetController(
    UserManager<AppUser> users, EmailSender mail, IWebHostEnvironment env,
    ILogger<PasswordResetController> log) : AppController
{
    private const string Sent = "Kalau email itu terdaftar, tautan untuk membuat password baru sudah dikirim. Cek kotak masuk dan spam.";

    [HttpGet("lupa-password")]
    public IActionResult Forgot() => View();

    [HttpPost("lupa-password"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Forgot(string? email)
    {
        // Tautan reset membuka akun orang, jadi hanya boleh tampil di layar kalau dibuka dari komputer server sendiri.
        var local = env.IsDevelopment() && HttpContext.Connection.RemoteIpAddress is { } ip && IPAddress.IsLoopback(ip);
        if (string.IsNullOrWhiteSpace(email))
        {
            ModelState.AddModelError("email", "Email wajib diisi.");
            return View();
        }
        if (!mail.IsConfigured && !local)
        {
            ModelState.AddModelError("email", "Pengiriman email belum diatur. Hubungi pengelola Legits.");
            return View();
        }

        // Jawabannya sama untuk email yang terdaftar maupun tidak, supaya daftar akun tidak bisa ditebak.
        var u = await users.FindByEmailAsync(email.Trim());
        if (u is not null)
        {
            var token = await users.GeneratePasswordResetTokenAsync(u);
            var path = $"/akun/reset-password?email={Uri.EscapeDataString(u.Email!)}&token={Uri.EscapeDataString(token)}";
            if (!mail.IsConfigured) TempData["devLink"] = path;
            else
            {
                try
                {
                    await mail.SendAsync(u.Email!, "Buat password baru di Legits",
                        $"Halo {u.FirstName},\n\nBuka tautan ini untuk membuat password baru:\n{mail.BaseUrl}{path}\n\nBerlaku 24 jam. Kalau kamu tidak memintanya, abaikan saja.");
                }
                catch (SmtpException ex) { log.LogError(ex, "Gagal mengirim email reset password"); }
            }
        }
        Toast(Sent, "info");
        return RedirectToAction(nameof(Forgot));
    }

    [HttpGet("reset-password")]
    public IActionResult Reset(string? email, string? token) =>
        View(new ResetPasswordVm { Email = email ?? "", Token = token ?? "" });

    [HttpPost("reset-password"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Reset(ResetPasswordVm vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var u = await users.FindByEmailAsync(vm.Email);
        var result = u is null ? null : await users.ResetPasswordAsync(u, vm.Token, vm.Password);
        if (result is not { Succeeded: true })
        {
            var weak = result?.Errors.Where(e => e.Code.StartsWith("Password")).ToList() ?? [];
            if (weak.Count == 0) ModelState.AddModelError("", "Tautannya sudah tidak berlaku. Minta tautan baru.");
            foreach (var e in weak) ModelState.AddModelError(nameof(vm.Password), e.Description);
            return View(vm);
        }
        await users.SetLockoutEndDateAsync(u!, null);
        await users.ResetAccessFailedCountAsync(u!);
        Toast("Password baru tersimpan. Silakan masuk.");
        return Redirect("/akun/masuk");
    }
}
