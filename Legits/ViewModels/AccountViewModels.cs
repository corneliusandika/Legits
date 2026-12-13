using System.ComponentModel.DataAnnotations;

namespace Legits.ViewModels;

public class LoginVm
{
    [Required(ErrorMessage = "Email wajib diisi.")]
    [EmailAddress(ErrorMessage = "Format email tidak valid.")]
    [Display(Name = "Email")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Password wajib diisi.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string Password { get; set; } = "";

    [Display(Name = "Ingat saya")]
    public bool RememberMe { get; set; } = true;

    public string? ReturnUrl { get; set; }
}

public class RegisterVm
{
    [Required(ErrorMessage = "Nama wajib diisi.")]
    [StringLength(80, MinimumLength = 3, ErrorMessage = "Nama 3–80 karakter.")]
    [Display(Name = "Nama lengkap")]
    public string FullName { get; set; } = "";

    [Required(ErrorMessage = "Email wajib diisi.")]
    [EmailAddress(ErrorMessage = "Format email tidak valid.")]
    [StringLength(120)]
    [Display(Name = "Email")]
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Nomor WhatsApp wajib diisi.")]
    [RegularExpression(Phone.Pattern, ErrorMessage = "Nomor WhatsApp tidak valid. Contoh: 081234567890.")]
    [Display(Name = "Nomor WhatsApp")]
    public string WhatsApp { get; set; } = "";

    [StringLength(80, ErrorMessage = "Maksimal 80 karakter.")]
    [Display(Name = "Jurusan")]
    public string? Major { get; set; }

    [Required(ErrorMessage = "Password wajib diisi.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Password minimal 8 karakter.")]
    [RegularExpression(@"^(?=.*[A-Z])(?=.*[0-9])(?=.*[^a-zA-Z0-9]).*$", ErrorMessage = "Password belum memenuhi semua syarat.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string Password { get; set; } = "";

    [Required(ErrorMessage = "Ulangi password.")]
    [DataType(DataType.Password)]
    [Compare(nameof(Password), ErrorMessage = "Password tidak sama.")]
    [Display(Name = "Ulangi password")]
    public string ConfirmPassword { get; set; } = "";

    public string? ReturnUrl { get; set; }
}

public class ProfileVm
{
    public string Email { get; set; } = "";

    [Required(ErrorMessage = "Nama wajib diisi.")]
    [StringLength(80, MinimumLength = 3, ErrorMessage = "Nama 3–80 karakter.")]
    [Display(Name = "Nama lengkap")]
    public string FullName { get; set; } = "";

    [StringLength(60, ErrorMessage = "Maksimal 60 karakter.")]
    [Display(Name = "Nama dapur / toko")]
    public string? ShopName { get; set; }

    [Required(ErrorMessage = "Nomor WhatsApp wajib diisi.")]
    [RegularExpression(Phone.Pattern, ErrorMessage = "Nomor WhatsApp tidak valid. Contoh: 081234567890.")]
    [Display(Name = "Nomor WhatsApp")]
    public string WhatsApp { get; set; } = "";

    [StringLength(80, ErrorMessage = "Maksimal 80 karakter.")]
    [Display(Name = "Jurusan")]
    public string? Major { get; set; }

    [StringLength(300, ErrorMessage = "Maksimal 300 karakter.")]
    [Display(Name = "Bio singkat")]
    public string? Bio { get; set; }
}

public class ChangePasswordVm
{
    [Required(ErrorMessage = "Password lama wajib diisi.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password lama")]
    public string CurrentPassword { get; set; } = "";

    [Required(ErrorMessage = "Password baru wajib diisi.")]
    [StringLength(100, MinimumLength = 8, ErrorMessage = "Password minimal 8 karakter.")]
    [RegularExpression(@"^(?=.*[A-Z])(?=.*[0-9])(?=.*[^a-zA-Z0-9]).*$", ErrorMessage = "Password belum memenuhi semua syarat.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password baru")]
    public string NewPassword { get; set; } = "";

    [Required(ErrorMessage = "Ulangi password baru.")]
    [DataType(DataType.Password)]
    [Compare(nameof(NewPassword), ErrorMessage = "Password tidak sama.")]
    [Display(Name = "Ulangi password baru")]
    public string ConfirmPassword { get; set; } = "";
}

public class DeleteAccountVm
{
    [Required(ErrorMessage = "Masukkan password untuk konfirmasi.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password")]
    public string Password { get; set; } = "";

    public bool HasActiveOrders { get; set; }
    public int ProductCount { get; set; }
    public int OrderCount { get; set; }
}

public static class Phone
{
    public const string Pattern = @"^\s*(\+?62|0)8[0-9\s\-]{7,14}\s*$";

    /// <summary>"0812-3456 7890" → "6281234567890"</summary>
    public static string Normalize(string input)
    {
        var digits = new string(input.Where(char.IsDigit).ToArray());
        if (digits.StartsWith('0')) digits = "62" + digits[1..];
        return digits;
    }

    /// <summary>"6281234567890" → "0812-3456-7890"</summary>
    public static string Display(string? stored)
    {
        if (string.IsNullOrEmpty(stored)) return "";
        var local = stored.StartsWith("62") ? "0" + stored[2..] : stored;
        return local.Length > 8 ? $"{local[..4]}-{local[4..8]}-{local[8..]}" : local;
    }
}

public class ResetPasswordVm
{
    [Required] public string Email { get; set; } = "";
    [Required] public string Token { get; set; } = "";

    [Required(ErrorMessage = "Password wajib diisi.")]
    [DataType(DataType.Password)]
    [Display(Name = "Password baru")]
    public string Password { get; set; } = "";

    [DataType(DataType.Password)]
    [Display(Name = "Ulangi password")]
    [Compare(nameof(Password), ErrorMessage = "Ulangan password tidak sama.")]
    public string ConfirmPassword { get; set; } = "";
}
