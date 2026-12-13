using System.ComponentModel.DataAnnotations;

namespace Legits.Models;

public enum Category
{
    [Display(Name = "Makanan berat")] MakananBerat = 0,
    [Display(Name = "Camilan")] Camilan = 1,
    [Display(Name = "Minuman")] Minuman = 2,
    [Display(Name = "Dessert")] Dessert = 3,
    [Display(Name = "Lainnya")] Lainnya = 4
}

public class Product
{
    public int Id { get; set; }
    public string SellerId { get; set; } = "";
    public AppUser Seller { get; set; } = null!;

    public string Name { get; set; } = "";
    public string Description { get; set; } = "";
    public int Price { get; set; }
    public Category Category { get; set; }

    public Guid? ImageId { get; set; }
    public StoredImage? Image { get; set; }

    public bool IsArchived { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }

    public ICollection<Batch> Batches { get; set; } = new List<Batch>();
}

public class StoredImage
{
    public Guid Id { get; set; }
    public byte[] Data { get; set; } = [];
    public string ContentType { get; set; } = "";
    /// <summary>Bukti transfer dan QRIS: tidak boleh dibuka lewat /img/{id}.</summary>
    public bool IsPrivate { get; set; }
    public DateTime CreatedAt { get; set; }
}

public class PickupPoint
{
    public int Id { get; set; }
    public string SellerId { get; set; } = "";
    public AppUser Seller { get; set; } = null!;
    public string Name { get; set; } = "";
    public string? Notes { get; set; }
    public DateTime CreatedAt { get; set; }
}
