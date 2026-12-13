using System.Net;
using System.Net.Mail;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Legits.Models;

namespace Legits.Infrastructure;

/// <summary>Aturan email ITS. Hanya domain persis yang diterima, bukan sekadar akhiran.</summary>
public static class ItsEmail
{
    private static readonly string[] Domains = ["student.its.ac.id", "its.ac.id"];

    public static string? Normalize(string? input)
    {
        var email = input?.Trim().ToLowerInvariant();
        if (string.IsNullOrEmpty(email) || email.Length > 120 || email.Any(char.IsWhiteSpace)) return null;
        var parts = email.Split('@');
        return parts.Length == 2 && parts[0].Length > 0 && Domains.Contains(parts[1]) ? email : null;
    }
}

/// <summary>Pengirim email lewat SMTP, diatur di bagian "Email" pada konfigurasi.</summary>
public class EmailSender(IConfiguration config)
{
    /// <summary>"App:BaseUrl" wajib diisi supaya tautan di email tidak mengikuti header Host dari peminta.</summary>
    public bool IsConfigured => !string.IsNullOrEmpty(config["Email:Host"]) && !string.IsNullOrEmpty(BaseUrl);

    public string? BaseUrl => config["App:BaseUrl"]?.TrimEnd('/');

    public async Task SendAsync(string to, string subject, string body)
    {
        using var smtp = new SmtpClient(config["Email:Host"], config.GetValue("Email:Port", 587))
        {
            EnableSsl = true,
            Credentials = new NetworkCredential(config["Email:User"], config["Email:Password"])
        };
        using var message = new MailMessage(config["Email:From"] ?? config["Email:User"]!, to, subject, body);
        await smtp.SendMailAsync(message);
    }
}

/// <summary>Aksi jualan hanya untuk akun yang sudah diverifikasi lewat email ITS.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class)]
public sealed class ItsSellerOnlyAttribute : Attribute, IAsyncActionFilter
{
    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        var http = context.HttpContext;
        var user = await http.RequestServices.GetRequiredService<UserManager<AppUser>>().GetUserAsync(http.User);
        if (user?.IsItsVerified == true)
        {
            await next();
            return;
        }
        var temp = http.RequestServices.GetRequiredService<ITempDataDictionaryFactory>().GetTempData(http);
        temp["toast"] = "Verifikasi akun ITS dulu supaya bisa jualan.";
        temp["toastTone"] = "info";
        context.Result = new RedirectResult("/akun/verifikasi-its");
    }
}
