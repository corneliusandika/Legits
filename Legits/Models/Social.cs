namespace Legits.Models;

/// <summary>Seseorang mengikuti sebuah toko.</summary>
public class Follow
{
    public string FollowerId { get; set; } = "";
    public AppUser Follower { get; set; } = null!;
    public string SellerId { get; set; } = "";
    public AppUser Seller { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
}

/// <summary>Menu yang disimpan pembeli.</summary>
public class Favorite
{
    public string UserId { get; set; } = "";
    public AppUser User { get; set; } = null!;
    public int ProductId { get; set; }
    public Product Product { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
}

public class Notification
{
    public int Id { get; set; }
    public string UserId { get; set; } = "";
    public AppUser User { get; set; } = null!;
    public string Title { get; set; } = "";
    public string? Text { get; set; }
    /// <summary>Alamat lokal yang dibuka saat notifikasi diklik.</summary>
    public string Url { get; set; } = "";
    public bool IsRead { get; set; }
    public DateTime CreatedAt { get; set; }
}
