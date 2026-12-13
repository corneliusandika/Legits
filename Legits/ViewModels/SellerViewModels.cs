using System.ComponentModel.DataAnnotations;
using Legits.Models;

namespace Legits.ViewModels;

public class ProductFormVm
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Nama produk wajib diisi.")]
    [StringLength(80, MinimumLength = 3, ErrorMessage = "Nama 3–80 karakter.")]
    [Display(Name = "Nama produk")]
    public string Name { get; set; } = "";

    [Required(ErrorMessage = "Deskripsi wajib diisi.")]
    [StringLength(600, MinimumLength = 10, ErrorMessage = "Deskripsi 10–600 karakter.")]
    [Display(Name = "Deskripsi")]
    public string Description { get; set; } = "";

    [Required(ErrorMessage = "Harga wajib diisi.")]
    [Range(500, 500000, ErrorMessage = "Harga antara Rp500 dan Rp500.000.")]
    [Display(Name = "Harga per porsi")]
    public int? Price { get; set; }

    [Display(Name = "Kategori")]
    public Category Category { get; set; } = Category.Camilan;

    [Display(Name = "Foto produk")]
    public IFormFile? Photo { get; set; }

    [Display(Name = "Hapus foto")]
    public bool RemovePhoto { get; set; }

    public Guid? ExistingImageId { get; set; }
}

public class PickupPointFormVm
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Nama titik ambil wajib diisi.")]
    [StringLength(80, MinimumLength = 3, ErrorMessage = "Nama 3–80 karakter.")]
    [Display(Name = "Nama lokasi")]
    public string Name { get; set; } = "";

    [StringLength(200, ErrorMessage = "Maksimal 200 karakter.")]
    [Display(Name = "Petunjuk (opsional)")]
    public string? Notes { get; set; }
}

public class BatchFormVm
{
    public int? Id { get; set; }

    [Required(ErrorMessage = "Pilih produk.")]
    [Display(Name = "Produk")]
    public int? ProductId { get; set; }

    [Required(ErrorMessage = "Kuota wajib diisi.")]
    [Range(1, 500, ErrorMessage = "Kuota 1–500 porsi.")]
    [Display(Name = "Kuota porsi")]
    public int? Quota { get; set; }

    [Required(ErrorMessage = "Waktu tutup PO wajib diisi.")]
    [Display(Name = "PO ditutup")]
    public DateTime? OrderCloseAt { get; set; }

    [Required(ErrorMessage = "Waktu mulai ambil wajib diisi.")]
    [Display(Name = "Mulai ambil")]
    public DateTime? PickupStartAt { get; set; }

    [Required(ErrorMessage = "Waktu selesai ambil wajib diisi.")]
    [Display(Name = "Selesai ambil")]
    public DateTime? PickupEndAt { get; set; }

    [Required(ErrorMessage = "Titik ambil wajib diisi.")]
    [StringLength(120, ErrorMessage = "Maksimal 120 karakter.")]
    [Display(Name = "Titik ambil")]
    public string PickupLocation { get; set; } = "";

    [StringLength(300, ErrorMessage = "Maksimal 300 karakter.")]
    [Display(Name = "Catatan untuk pembeli")]
    public string? Note { get; set; }

    // Tampilan saja
    public int Reserved { get; set; }
    public string? ProductName { get; set; }
    /// <summary>Waktu tutup PO lama yang disalin.</summary>
    public DateTime? CopiedFrom { get; set; }
    public List<ProductOption> Products { get; set; } = [];
    public List<PickupPoint> PickupPoints { get; set; } = [];
}

public record ProductOption(int Id, string Name, int Price, bool HasRunningBatch);

public class KitchenDashboardVm
{
    public required Models.AppUser Seller { get; init; }
    public required Services.ShopStats Stats { get; init; }
    public int Followers { get; init; }
    public int UnansweredReviews { get; init; }
    public int RunningBatches { get; init; }
    public int OrdersToProcess { get; init; }
    public int PaidRevenue7d { get; init; }
    public int ProductCount { get; init; }
    public int PickupPointCount { get; init; }
    public List<Batch> Batches { get; init; } = [];
    public List<Order> LatestOrders { get; init; } = [];
}

/// <summary>Reopen: tampilkan tombol "Buka lagi" untuk PO yang sudah lewat.</summary>
public record BatchRowVm(Batch Batch, DateTime Now, bool Reopen = false);
