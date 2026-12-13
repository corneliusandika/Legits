using System.ComponentModel.DataAnnotations;
using System.Reflection;
using Legits.Models;
using Legits.Services;

namespace Legits.Infrastructure;

/// <summary>Helper tampilan untuk Razor view.</summary>
public static class Ui
{
    public static Microsoft.AspNetCore.Html.IHtmlContent Icon(string name, string? cls = null) =>
        new Microsoft.AspNetCore.Html.HtmlString($"<svg class=\"ico {cls}\" aria-hidden=\"true\" focusable=\"false\"><use href=\"#i-{name}\"/></svg>");

    public static string Name(Enum value) =>
        value.GetType().GetMember(value.ToString()).FirstOrDefault()?
            .GetCustomAttribute<DisplayAttribute>()?.GetName() ?? value.ToString();

    public static string Rp(int amount) => Wib.Rupiah(amount);

    /// <summary>Huruf besar di awal, untuk teks seperti "hari ini" yang berdiri sendiri.</summary>
    public static string Cap(string text) => text.Length == 0 ? text : char.ToUpper(text[0]) + text[1..];

    public static string StateLabel(BatchState s) => s switch
    {
        BatchState.Open => "Buka",
        BatchState.SoldOut => "Habis",
        BatchState.Closed => "Ditutup",
        _ => "Dibatalkan"
    };

    /// <summary>Kelas CSS untuk kartu/cincin: buka, mendesak (&lt; 1 jam atau &lt; 5 porsi), habis, ditutup, batal.</summary>
    public static string StateClass(Batch b, DateTime now)
    {
        var s = b.StateAt(now);
        return s switch
        {
            BatchState.Open when b.OrderCloseAt - now < TimeSpan.FromHours(1) || b.Remaining < 5 => "is-urgent",
            BatchState.Open => "is-open",
            BatchState.SoldOut => "is-soldout",
            BatchState.Closed => "is-closed",
            _ => "is-cancelled"
        };
    }

    /// <summary>Teks hitung mundur awal (JS memperbaruinya).</summary>
    public static string Countdown(DateTime closeAt, DateTime now)
    {
        var d = closeAt - now;
        if (d <= TimeSpan.Zero) return "Ditutup";
        if (d.TotalMinutes < 60) return $"{(int)d.TotalMinutes} menit {d.Seconds:00} detik";
        if (d.TotalHours < 24) return $"{(int)d.TotalHours} jam {d.Minutes} menit";
        return $"{(int)d.TotalDays} hari {d.Hours} jam";
    }

    public static string Iso(DateTime utc) => DateTime.SpecifyKind(utc, DateTimeKind.Utc).ToString("o");

    public static string WaLink(string? phone, string message) =>
        string.IsNullOrEmpty(phone) ? "#" : $"https://wa.me/{phone}?text={Uri.EscapeDataString(message)}";

    /// <summary>Nilai rating untuk CSS. Titik desimal tetap, karena koma (id-ID) tidak valid di CSS.</summary>
    public static string RateStyle(double rating) =>
        "--rate:" + rating.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture);

    /// <summary>Warna khas toko, tetap sama selama nama tokonya sama.</summary>
    public static string Tone(AppUser seller) =>
        "tone-" + seller.DisplayShopName.Aggregate(0, (sum, c) => (sum * 31 + c) % 8_000) % 8;

    public static string ImageUrl(Guid? id) => id is null ? "" : $"/img/{id}";

    public static string CategoryIcon(Category c) => c switch
    {
        Category.MakananBerat => "bowl",
        Category.Camilan => "snack",
        Category.Minuman => "cup",
        Category.Dessert => "cake",
        _ => "utensils"
    };

    public static int StatusStep(OrderStatus s) => s switch
    {
        OrderStatus.Pending => 1,
        OrderStatus.Confirmed => 2,
        OrderStatus.Ready => 3,
        OrderStatus.Completed => 4,
        _ => 0
    };

    public static string StatusHint(Order o) => o.Status switch
    {
        OrderStatus.Pending => "Menunggu penjual mengonfirmasi pesananmu.",
        OrderStatus.Confirmed => "Penjual sudah konfirmasi. Datang di jam ambil, ya.",
        OrderStatus.Ready => "Pesananmu siap! Ambil di titik yang disepakati.",
        OrderStatus.Completed => "Pesanan selesai. Semoga enak!",
        _ => o.CancelledBy == CancelledBy.Seller ? "Dibatalkan oleh penjual." : "Kamu membatalkan pesanan ini."
    };

    public static string SellerActionLabel(OrderStatus next) => next switch
    {
        OrderStatus.Confirmed => "Konfirmasi",
        OrderStatus.Ready => "Siap diambil",
        OrderStatus.Completed => "Selesai",
        OrderStatus.Cancelled => "Batalkan",
        _ => Name(next)
    };

    public static string SellerActionIcon(OrderStatus next) => next switch
    {
        OrderStatus.Confirmed => "check",
        OrderStatus.Ready => "bag",
        OrderStatus.Completed => "check-double",
        _ => "x"
    };
}
