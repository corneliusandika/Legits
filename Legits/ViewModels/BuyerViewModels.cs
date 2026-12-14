using System.ComponentModel.DataAnnotations;
using Legits.Models;
using Legits.Services;

namespace Legits.ViewModels;

public class BrowseVm
{
    public string? Q { get; set; }
    public Category? Category { get; set; }
    public int? MaxPrice { get; set; }
    public string Sort { get; set; } = "segera";
    /// <summary>Hari ambil: "hari-ini", "besok", "nanti", atau null untuk semua.</summary>
    public string? Day { get; set; }
    /// <summary>Jurusan penjual.</summary>
    public string? Major { get; set; }
    /// <summary>Jurusan yang penjualnya sedang buka PO, untuk pilihan filter.</summary>
    public List<string> Majors { get; set; } = [];
    public List<Batch> Batches { get; set; } = [];
    public List<ShopTileVm> Shops { get; set; } = [];
    public Dictionary<int, SalesVm> Sales { get; set; } = [];
    public DateTime Now { get; set; }

    public bool HasFilter => !string.IsNullOrWhiteSpace(Q) || Category is not null || MaxPrice is not null || Day is not null || Major is not null;

    /// <summary>Alamat daftar menu dengan kategori/hari tertentu, filter lain tetap ikut.</summary>
    public string Url(Category? category, string? day)
    {
        var parts = new List<string>();
        if (!string.IsNullOrWhiteSpace(Q)) parts.Add("q=" + Uri.EscapeDataString(Q));
        if (category is not null) parts.Add("kategori=" + category);
        if (day is not null) parts.Add("hari=" + day);
        if (MaxPrice is not null) parts.Add("budget=" + MaxPrice);
        if (Major is not null) parts.Add("jurusan=" + Uri.EscapeDataString(Major));
        if (Sort != "segera") parts.Add("urut=" + Sort);
        return parts.Count == 0 ? "/menu" : "/menu?" + string.Join("&", parts);
    }
}

public class LandingVm
{
    /// <summary>PO yang masih bisa dipesan, dikelompokkan per hari ambil.</summary>
    public List<IGrouping<DateTime, Batch>> Days { get; init; } = [];
    public DateTime Now { get; init; }
}

public class ProductDetailVm
{
    public required Product Product { get; init; }
    public required ShopStats SellerStats { get; init; }
    public Batch? RunningBatch { get; init; }
    public List<Batch> PastBatches { get; init; } = [];
    public List<Review> Reviews { get; init; } = [];
    public List<Batch> SameShop { get; init; } = [];
    public List<Batch> OtherShops { get; init; } = [];
    public Dictionary<int, SalesVm> Sales { get; init; } = [];
    public Order? MyActiveOrder { get; init; }
    public bool IsOwner { get; init; }
    public bool IsFavorite { get; init; }
    public OrderFormVm Form { get; init; } = new();
    public DateTime Now { get; init; }
}

public class ShopVm
{
    public required AppUser Seller { get; init; }
    public required ShopStats Stats { get; init; }
    public int Followers { get; init; }
    public bool IsFollowing { get; init; }
    public List<Product> Products { get; init; } = [];
    public Dictionary<int, Batch> RunningBatches { get; init; } = [];
    public List<Review> Reviews { get; init; } = [];
    public Dictionary<int, SalesVm> Sales { get; init; } = [];
    public DateTime Now { get; init; }
}

public class PicksVm
{
    public List<Product> Menus { get; init; } = [];
    public Dictionary<int, Batch> Batches { get; init; } = [];
    public Dictionary<int, SalesVm> Sales { get; init; } = [];
    public List<ShopTileVm> Shops { get; init; } = [];
    public DateTime Now { get; init; }
}

public class OrderFormVm
{
    public int BatchId { get; set; }
    public int? OrderId { get; set; }

    [Range(1, OrderService.MaxPerOrder, ErrorMessage = "Jumlah 1–10 porsi.")]
    [Display(Name = "Jumlah")]
    public int Quantity { get; set; } = 1;

    [StringLength(200, ErrorMessage = "Maksimal 200 karakter.")]
    [Display(Name = "Catatan untuk penjual")]
    public string? Note { get; set; }
}

public class MyOrdersVm
{
    public string Tab { get; set; } = "aktif";
    public List<Order> Orders { get; set; } = [];
    public int ActiveCount { get; set; }
    public int DoneCount { get; set; }
    public int CancelledCount { get; set; }
    public DateTime Now { get; set; }
}

public class ReviewFormVm
{
    public int OrderId { get; set; }

    [Range(1, 5, ErrorMessage = "Pilih 1–5 bintang.")]
    [Display(Name = "Rating")]
    public int Rating { get; set; }

    [StringLength(400, ErrorMessage = "Maksimal 400 karakter.")]
    [Display(Name = "Ulasan")]
    public string? Comment { get; set; }

    public bool IsEdit { get; set; }
    public Order? Order { get; set; }
}

/// <summary>Angka ringkas sebuah menu atau toko: rata-rata bintang, jumlah ulasan, porsi terjual.</summary>
public record SalesVm(double? Average, int Reviews, int Sold);

/// <summary>Toko yang sedang punya PO, untuk deretan toko di beranda.</summary>
public record ShopTileVm(AppUser Seller, int OpenMenus, SalesVm? Sales);

/// <summary>Batang kuota: porsi terpesan dari kuota.</summary>
public record QuotaVm(int Remaining, int Quota);

/// <summary>Tombol simpan favorit. Compact untuk ikon di atas foto kartu.</summary>
public record FavoriteVm(int ProductId, string Name, bool On, bool Compact);

public record MenuCardVm(Product Product, Batch? Batch, DateTime Now, SalesVm? Sales = null, bool ShowShop = true);
