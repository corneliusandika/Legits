using Legits.Data;
using Legits.Models;

namespace Legits.Services;

public static class Notifier
{
    /// <summary>Menambahkan notifikasi ke context. Tersimpan bersama perubahan lain di SaveChanges berikutnya.</summary>
    public static void Notify(this AppDbContext db, string userId, string title, string? text, string url, DateTime now) =>
        db.Notifications.Add(new Notification
        {
            UserId = userId, Title = Cut(title, 200), Text = text is null ? null : Cut(text, 300), Url = url, CreatedAt = now
        });

    private static string Cut(string s, int max) => s.Length <= max ? s : s[..(max - 1)] + "…";
}
