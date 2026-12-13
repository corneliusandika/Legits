using Microsoft.AspNetCore.Identity;

namespace Legits.Models;

public class AppUser : IdentityUser
{
    public string FullName { get; set; } = "";
    public string? ShopName { get; set; }
    public string? WhatsApp { get; set; }
    public string? Major { get; set; }
    public string? Bio { get; set; }
    public DateTime CreatedAt { get; set; }

    /// <summary>Email ITS yang sudah dibuktikan miliknya. Terisi berarti boleh jualan.</summary>
    public string? ItsEmail { get; set; }
    public bool IsItsVerified => ItsEmail is not null;

    // Sisa fitur transfer; tidak dipakai lagi.
    public string? BankName { get; set; }
    public string? BankAccount { get; set; }
    public string? BankHolder { get; set; }
    public Guid? QrisImageId { get; set; }
    public StoredImage? QrisImage { get; set; }

    public ICollection<Product> Products { get; set; } = new List<Product>();
    public ICollection<PickupPoint> PickupPoints { get; set; } = new List<PickupPoint>();
    public ICollection<Order> Orders { get; set; } = new List<Order>();

    public string DisplayShopName => string.IsNullOrWhiteSpace(ShopName) ? $"Dapur {FirstName}" : ShopName!;

    public string FirstName => FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? FullName;

    public string Initials
    {
        get
        {
            var parts = FullName.Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length switch
            {
                0 => "?",
                1 => parts[0][..1].ToUpperInvariant(),
                _ => (parts[0][..1] + parts[^1][..1]).ToUpperInvariant()
            };
        }
    }
}
