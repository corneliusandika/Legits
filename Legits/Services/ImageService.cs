using Legits.Data;
using Legits.Models;

namespace Legits.Services;

public class ImageService(AppDbContext db, TimeProvider clock)
{
    public const long MaxBytes = 2 * 1024 * 1024;

    /// <summary>Validasi lewat ukuran dan magic bytes (bukan hanya ekstensi/Content-Type dari browser).</summary>
    public static string? Validate(IFormFile? file)
    {
        if (file is null || file.Length == 0) return null;
        if (file.Length > MaxBytes) return "Ukuran foto maksimal 2 MB.";
        using var s = file.OpenReadStream();
        Span<byte> head = stackalloc byte[12];
        var read = s.Read(head);
        return Sniff(head[..read]) is null ? "Foto harus berformat JPG, PNG, atau WebP." : null;
    }

    public static string? Sniff(ReadOnlySpan<byte> h)
    {
        if (h.Length >= 3 && h[0] == 0xFF && h[1] == 0xD8 && h[2] == 0xFF) return "image/jpeg";
        if (h.Length >= 8 && h[0] == 0x89 && h[1] == 0x50 && h[2] == 0x4E && h[3] == 0x47) return "image/png";
        if (h.Length >= 12 && h[0] == 'R' && h[1] == 'I' && h[2] == 'F' && h[3] == 'F'
            && h[8] == 'W' && h[9] == 'E' && h[10] == 'B' && h[11] == 'P') return "image/webp";
        return null;
    }

    /// <summary>Menambahkan foto ke context (belum disimpan). Panggil Validate dulu.</summary>
    public async Task<StoredImage> AddAsync(IFormFile file, bool isPrivate = false)
    {
        using var ms = new MemoryStream();
        await file.CopyToAsync(ms);
        var data = ms.ToArray();
        var image = new StoredImage
        {
            Id = Guid.NewGuid(),
            Data = data,
            ContentType = Sniff(data) ?? throw new InvalidOperationException("Format foto tidak dikenali."),
            IsPrivate = isPrivate,
            CreatedAt = clock.GetUtcNow().UtcDateTime
        };
        db.Images.Add(image);
        return image;
    }

    public void Remove(Guid? id)
    {
        if (id is null) return;
        // Foto pengganti harus tercatat dulu. Tanpa ini EF mengosongkan relasinya, jadi foto baru ikut hilang.
        db.ChangeTracker.DetectChanges();
        var image = db.Images.Local.FirstOrDefault(i => i.Id == id.Value) ?? new StoredImage { Id = id.Value };
        db.Images.Remove(image);
    }
}
