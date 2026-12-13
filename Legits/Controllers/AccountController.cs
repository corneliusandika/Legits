using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Legits.Data;
using Legits.Models;
using Legits.Services;
using Legits.ViewModels;

namespace Legits.Controllers;

[Route("akun")]
public class AccountController(
    UserManager<AppUser> users,
    SignInManager<AppUser> signIn,
    AppDbContext db, ImageService images) : AppController
{
    [HttpGet("masuk")]
    public IActionResult Login(string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated == true) return BackTo(returnUrl, "/menu");
        return View(new LoginVm { ReturnUrl = returnUrl });
    }

    [HttpPost("masuk"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Login(LoginVm vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var result = await signIn.PasswordSignInAsync(vm.Email.Trim(), vm.Password, vm.RememberMe, lockoutOnFailure: true);
        if (result.Succeeded)
        {
            var user = await users.FindByEmailAsync(vm.Email.Trim());
            Toast($"Halo lagi, {user?.FirstName}! 👋");
            return BackTo(vm.ReturnUrl, "/menu");
        }

        ModelState.AddModelError("", result.IsLockedOut
            ? "Terlalu banyak percobaan gagal. Coba lagi dalam 5 menit."
            : "Email atau password salah.");
        return View(vm);
    }

    [HttpGet("daftar")]
    public IActionResult Register(string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated == true) return BackTo(returnUrl, "/menu");
        return View(new RegisterVm { ReturnUrl = returnUrl });
    }

    [HttpPost("daftar"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Register(RegisterVm vm)
    {
        if (!ModelState.IsValid) return View(vm);

        var user = new AppUser
        {
            UserName = vm.Email.Trim(),
            Email = vm.Email.Trim(),
            FullName = vm.FullName.Trim(),
            WhatsApp = Phone.Normalize(vm.WhatsApp),
            Major = string.IsNullOrWhiteSpace(vm.Major) ? null : vm.Major.Trim(),
            CreatedAt = Now
        };
        var result = await users.CreateAsync(user, vm.Password);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors)
                ModelState.AddModelError(e.Code.Contains("Password") ? nameof(vm.Password) : e.Code.Contains("Email") || e.Code.Contains("UserName") ? nameof(vm.Email) : "", e.Description);
            return View(vm);
        }

        await signIn.SignInAsync(user, isPersistent: true);
        Toast($"Selamat datang di Legits, {user.FirstName}! 🎉");
        return BackTo(vm.ReturnUrl, "/menu");
    }

    [HttpPost("keluar"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        Toast("Kamu sudah keluar. Sampai jumpa! 👋", "info");
        return Redirect("/");
    }

    [Authorize, HttpGet("profil")]
    public async Task<IActionResult> Profile()
    {
        var u = await users.GetUserAsync(User) ?? throw new InvalidOperationException();
        return View(new ProfileVm
        {
            Email = u.Email ?? "", FullName = u.FullName, ShopName = u.ShopName,
            WhatsApp = Phone.Display(u.WhatsApp), Major = u.Major, Bio = u.Bio
        });
    }

    [Authorize, HttpPost("profil"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Profile(ProfileVm vm)
    {
        var u = await users.GetUserAsync(User) ?? throw new InvalidOperationException();
        vm.Email = u.Email ?? "";
        if (!ModelState.IsValid) return View(vm);

        u.FullName = vm.FullName.Trim();
        u.ShopName = string.IsNullOrWhiteSpace(vm.ShopName) ? null : vm.ShopName.Trim();
        u.WhatsApp = Phone.Normalize(vm.WhatsApp);
        u.Major = string.IsNullOrWhiteSpace(vm.Major) ? null : vm.Major.Trim();
        u.Bio = string.IsNullOrWhiteSpace(vm.Bio) ? null : vm.Bio.Trim();
        await users.UpdateAsync(u);
        await signIn.RefreshSignInAsync(u);
        Toast("Profil tersimpan.");
        return RedirectToAction(nameof(Profile));
    }

    [Authorize, HttpGet("password")]
    public IActionResult ChangePassword() => View(new ChangePasswordVm());

    [Authorize, HttpPost("password"), ValidateAntiForgeryToken]
    public async Task<IActionResult> ChangePassword(ChangePasswordVm vm)
    {
        if (!ModelState.IsValid) return View(vm);
        var u = await users.GetUserAsync(User) ?? throw new InvalidOperationException();
        var result = await users.ChangePasswordAsync(u, vm.CurrentPassword, vm.NewPassword);
        if (!result.Succeeded)
        {
            foreach (var e in result.Errors)
                ModelState.AddModelError(e.Code == "PasswordMismatch" ? nameof(vm.CurrentPassword) : nameof(vm.NewPassword), e.Description);
            return View(vm);
        }
        await signIn.RefreshSignInAsync(u);
        Toast("Password berhasil diganti.");
        return RedirectToAction(nameof(Profile));
    }

    [Authorize, HttpGet("hapus")]
    public async Task<IActionResult> Delete() => View(await BuildDeleteVm(new DeleteAccountVm()));

    [Authorize, HttpPost("hapus"), ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(DeleteAccountVm vm)
    {
        await BuildDeleteVm(vm);
        if (!ModelState.IsValid) return View(vm);
        if (vm.HasActiveOrders)
        {
            ModelState.AddModelError("", "Masih ada pesanan yang berjalan. Selesaikan atau batalkan dulu.");
            return View(vm);
        }

        var u = await users.GetUserAsync(User) ?? throw new InvalidOperationException();
        if (!await users.CheckPasswordAsync(u, vm.Password))
        {
            ModelState.AddModelError(nameof(vm.Password), "Password salah.");
            return View(vm);
        }

        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            // Yang tidak ikut cascade dihapus dulu: pesanan sebagai pembeli (beserta ulasannya), favorit, dan ikutan.
            // Produk, PO, pesanan di PO tersebut, titik ambil, pengikut, dan notifikasi ikut terhapus bersama user.
            var imageIds = (await db.Products.Where(p => p.SellerId == u.Id).Select(p => p.ImageId)
                .Concat(db.Orders.Where(o => o.BuyerId == u.Id || o.Batch.Product.SellerId == u.Id).Select(o => o.ProofImageId))
                .ToListAsync()).Append(u.QrisImageId).OfType<Guid>().ToList();
            await db.Orders.Where(o => o.BuyerId == u.Id).ExecuteDeleteAsync();
            await db.Favorites.Where(f => f.UserId == u.Id).ExecuteDeleteAsync();
            await db.Follows.Where(f => f.FollowerId == u.Id).ExecuteDeleteAsync();
            await db.Products.Where(p => p.SellerId == u.Id).ExecuteDeleteAsync();
            var result = await users.DeleteAsync(u);
            if (!result.Succeeded) throw new InvalidOperationException("Gagal menghapus akun.");
            await db.Images.Where(i => imageIds.Contains(i.Id)).ExecuteDeleteAsync();
            await tx.CommitAsync();
        });

        await signIn.SignOutAsync();
        Toast("Akunmu sudah dihapus. Terima kasih sudah mampir di Legits.", "info");
        return Redirect("/");
    }

    private async Task<DeleteAccountVm> BuildDeleteVm(DeleteAccountVm vm)
    {
        var id = UserId;
        vm.HasActiveOrders =
            await db.Orders.AnyAsync(o => o.BuyerId == id && o.Status != OrderStatus.Completed && o.Status != OrderStatus.Cancelled) ||
            await db.Orders.AnyAsync(o => o.Batch.Product.SellerId == id && o.Status != OrderStatus.Completed && o.Status != OrderStatus.Cancelled);
        vm.ProductCount = await db.Products.CountAsync(p => p.SellerId == id);
        vm.OrderCount = await db.Orders.CountAsync(o => o.BuyerId == id);
        return vm;
    }
}
