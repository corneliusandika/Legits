using System.Net;
using System.Net.Mail;

namespace Legits.Infrastructure;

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
