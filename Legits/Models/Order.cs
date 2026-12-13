using System.ComponentModel.DataAnnotations;

namespace Legits.Models;

public enum OrderStatus
{
    [Display(Name = "Menunggu konfirmasi")] Pending = 0,
    [Display(Name = "Dikonfirmasi")] Confirmed = 1,
    [Display(Name = "Siap diambil")] Ready = 2,
    [Display(Name = "Selesai")] Completed = 3,
    [Display(Name = "Dibatalkan")] Cancelled = 4
}

// Legits hanya menerima tunai saat ambil. Nilai Transfer dan kolom bukti tinggal untuk data lama.
public enum PaymentMethod
{
    [Display(Name = "Tunai saat ambil")] Cash = 0,
    [Display(Name = "Transfer")] Transfer = 1
}

public enum CancelledBy
{
    Buyer = 0,
    Seller = 1
}

public class Order
{
    public int Id { get; set; }
    public int BatchId { get; set; }
    public Batch Batch { get; set; } = null!;
    public string BuyerId { get; set; } = "";
    public AppUser Buyer { get; set; } = null!;

    public int Quantity { get; set; }
    public int UnitPrice { get; set; }
    public string? Note { get; set; }
    public PaymentMethod PaymentMethod { get; set; }
    public bool IsPaid { get; set; }
    /// <summary>Foto bukti transfer dari pembeli.</summary>
    public Guid? ProofImageId { get; set; }
    public StoredImage? ProofImage { get; set; }

    public OrderStatus Status { get; set; }
    public CancelledBy? CancelledBy { get; set; }

    /// <summary>Empat digit yang ditunjukkan pembeli di titik ambil.</summary>
    public int PickupCode { get; set; } = NewPickupCode();

    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public Review? Review { get; set; }

    /// <summary>Kode acak yang belum dipakai pesanan lain di PO yang sama.</summary>
    public static int NewPickupCode(IReadOnlySet<int>? taken = null)
    {
        int code;
        do code = Random.Shared.Next(1000, 10000);
        while (taken?.Contains(code) == true);
        return code;
    }

    public int Total => Quantity * UnitPrice;

    public bool IsActive => Status is OrderStatus.Pending or OrderStatus.Confirmed or OrderStatus.Ready;

    /// <summary>Pembeli boleh mengubah jumlah/catatan selama pesanan masih menunggu dan PO masih buka.</summary>
    public bool BuyerCanEdit(DateTime utcNow) =>
        Status == OrderStatus.Pending && !Batch.IsCancelled && utcNow < Batch.OrderCloseAt;

    /// <summary>Pembeli boleh membatalkan sebelum PO ditutup, selama belum siap diambil.</summary>
    public bool BuyerCanCancel(DateTime utcNow) =>
        Status is OrderStatus.Pending or OrderStatus.Confirmed && utcNow < Batch.OrderCloseAt;
}

public class Review
{
    public int Id { get; set; }
    public int OrderId { get; set; }
    public Order Order { get; set; } = null!;
    public int Rating { get; set; }
    public string? Comment { get; set; }
    /// <summary>Balasan dari penjual.</summary>
    public string? Reply { get; set; }
    public DateTime? RepliedAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}
