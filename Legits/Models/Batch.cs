namespace Legits.Models;

public enum BatchState
{
    Open,
    SoldOut,
    Closed,
    Cancelled
}

/// <summary>Satu sesi pre-order untuk sebuah produk.</summary>
public class Batch
{
    public int Id { get; set; }
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;

    public int Quota { get; set; }
    /// <summary>Jumlah porsi yang sudah dipesan (pesanan yang tidak dibatalkan).</summary>
    public int Reserved { get; set; }

    public DateTime OrderCloseAt { get; set; }
    public DateTime PickupStartAt { get; set; }
    public DateTime PickupEndAt { get; set; }
    public string PickupLocation { get; set; } = "";
    public string? Note { get; set; }

    public bool IsCancelled { get; set; }
    public DateTime CreatedAt { get; set; }

    public ICollection<Order> Orders { get; set; } = new List<Order>();

    public int Remaining => Math.Max(0, Quota - Reserved);

    public BatchState StateAt(DateTime utcNow)
    {
        if (IsCancelled) return BatchState.Cancelled;
        if (utcNow >= OrderCloseAt) return BatchState.Closed;
        if (Reserved >= Quota) return BatchState.SoldOut;
        return BatchState.Open;
    }

    public bool IsOpenAt(DateTime utcNow) => StateAt(utcNow) == BatchState.Open;
}
