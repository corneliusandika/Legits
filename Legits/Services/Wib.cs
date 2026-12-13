using System.Globalization;

namespace Legits.Services;

/// <summary>Konversi waktu UTC ↔ WIB (Asia/Jakarta, UTC+7 tanpa DST) dan format tampilan berbahasa Indonesia.</summary>
public static class Wib
{
    public static readonly CultureInfo Id = CultureInfo.GetCultureInfo("id-ID");
    private static readonly TimeSpan Offset = TimeSpan.FromHours(7);

    public static DateTime ToWib(DateTime utc) =>
        DateTime.SpecifyKind(DateTime.SpecifyKind(utc, DateTimeKind.Utc).Add(Offset), DateTimeKind.Unspecified);

    /// <summary>Nilai dari input datetime-local dianggap WIB.</summary>
    public static DateTime ToUtc(DateTime wib) =>
        DateTime.SpecifyKind(wib.Ticks < Offset.Ticks ? DateTime.MinValue : wib - Offset, DateTimeKind.Utc);

    /// <summary>Nilai untuk atribut value pada input datetime-local.</summary>
    public static string InputValue(DateTime utc) => ToWib(utc).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);

    /// <summary>"Sen, 14 Des · 12.00"</summary>
    public static string Short(DateTime utc) => ToWib(utc).ToString("ddd, d MMM · HH.mm", Id);

    /// <summary>"Senin, 14 Desember 2026 pukul 12.00"</summary>
    public static string Long(DateTime utc) => ToWib(utc).ToString("dddd, d MMMM yyyy 'pukul' HH.mm", Id);

    public static string Time(DateTime utc) => ToWib(utc).ToString("HH.mm", Id);

    /// <summary>"hari ini", "besok", atau "Senin, 14 Des" dilihat dari waktu sekarang.</summary>
    public static string Day(DateTime utc, DateTime nowUtc, bool pendek = false)
    {
        var d = ToWib(utc);
        return (d.Date - ToWib(nowUtc).Date).Days switch
        {
            0 => "hari ini",
            1 => "besok",
            _ => d.ToString(pendek ? "ddd, d MMM" : "dddd, d MMM", Id)
        };
    }

    /// <summary>"hari ini, 12.00–13.30"</summary>
    public static string DayRange(DateTime startUtc, DateTime endUtc, DateTime nowUtc) =>
        ToWib(startUtc).Date == ToWib(endUtc).Date
            ? $"{Day(startUtc, nowUtc)}, {Time(startUtc)}–{Time(endUtc)}"
            : $"{Day(startUtc, nowUtc)}, {Time(startUtc)} – {Day(endUtc, nowUtc)}, {Time(endUtc)}";

    public static string Date(DateTime utc) => ToWib(utc).ToString("d MMM yyyy", Id);

    /// <summary>"Sen, 14 Des · 12.00–13.00" (tanggal sekali bila di hari yang sama)</summary>
    public static string Range(DateTime startUtc, DateTime endUtc)
    {
        var s = ToWib(startUtc);
        var e = ToWib(endUtc);
        return s.Date == e.Date
            ? $"{s.ToString("ddd, d MMM · HH.mm", Id)}–{e.ToString("HH.mm", Id)}"
            : $"{Short(startUtc)} – {Short(endUtc)}";
    }

    /// <summary>Teks relatif singkat: "2 jam lagi", "15 menit lagi", "kemarin".</summary>
    public static string Relative(DateTime utc, DateTime nowUtc)
    {
        var d = utc - nowUtc;
        var future = d > TimeSpan.Zero;
        var a = d.Duration();
        string core =
            a.TotalMinutes < 1 ? "kurang dari semenit" :
            a.TotalMinutes < 60 ? $"{(int)a.TotalMinutes} menit" :
            a.TotalHours < 24 ? $"{(int)a.TotalHours} jam" :
            $"{(int)a.TotalDays} hari";
        return future ? $"{core} lagi" : $"{core} lalu";
    }

    public static string Rupiah(int amount) => "Rp" + amount.ToString("N0", Id);
}
