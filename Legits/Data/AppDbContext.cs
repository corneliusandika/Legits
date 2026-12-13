using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using Legits.Models;

namespace Legits.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<AppUser>(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<StoredImage> Images => Set<StoredImage>();
    public DbSet<PickupPoint> PickupPoints => Set<PickupPoint>();
    public DbSet<Batch> Batches => Set<Batch>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<Review> Reviews => Set<Review>();
    public DbSet<Follow> Follows => Set<Follow>();
    public DbSet<Favorite> Favorites => Set<Favorite>();
    public DbSet<Notification> Notifications => Set<Notification>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<AppUser>(e =>
        {
            e.Property(u => u.FullName).HasMaxLength(80).IsRequired();
            e.Property(u => u.ShopName).HasMaxLength(60);
            e.Property(u => u.WhatsApp).HasMaxLength(20);
            e.Property(u => u.Major).HasMaxLength(80);
            e.Property(u => u.Bio).HasMaxLength(300);
            e.Property(u => u.BankName).HasMaxLength(40);
            e.Property(u => u.BankAccount).HasMaxLength(30);
            e.Property(u => u.BankHolder).HasMaxLength(80);
            e.Property(u => u.ItsEmail).HasMaxLength(120);
            e.HasIndex(u => u.ItsEmail).IsUnique();
            e.HasOne(u => u.QrisImage).WithMany().HasForeignKey(u => u.QrisImageId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Product>(e =>
        {
            e.Property(p => p.Name).HasMaxLength(80).IsRequired();
            e.Property(p => p.Description).HasMaxLength(600).IsRequired();
            e.HasOne(p => p.Seller).WithMany(u => u.Products)
                .HasForeignKey(p => p.SellerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(p => p.Image).WithMany()
                .HasForeignKey(p => p.ImageId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(p => new { p.SellerId, p.IsArchived });
        });

        b.Entity<StoredImage>(e =>
        {
            e.Property(i => i.ContentType).HasMaxLength(40).IsRequired();
        });

        b.Entity<PickupPoint>(e =>
        {
            e.Property(p => p.Name).HasMaxLength(80).IsRequired();
            e.Property(p => p.Notes).HasMaxLength(200);
            e.HasOne(p => p.Seller).WithMany(u => u.PickupPoints)
                .HasForeignKey(p => p.SellerId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Batch>(e =>
        {
            e.Property(x => x.PickupLocation).HasMaxLength(120).IsRequired();
            e.Property(x => x.Note).HasMaxLength(300);
            e.HasOne(x => x.Product).WithMany(p => p.Batches)
                .HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => x.OrderCloseAt);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_Batch_Quota", "[Quota] > 0");
                t.HasCheckConstraint("CK_Batch_Reserved", "[Reserved] >= 0 AND [Reserved] <= [Quota]");
            });
        });

        b.Entity<Order>(e =>
        {
            e.Property(o => o.Note).HasMaxLength(200);
            e.HasOne(o => o.Batch).WithMany(x => x.Orders)
                .HasForeignKey(o => o.BatchId).OnDelete(DeleteBehavior.Cascade);
            // Restrict: SQL Server menolak dua jalur cascade (User→Product→Batch→Order dan User→Order).
            e.HasOne(o => o.Buyer).WithMany(u => u.Orders)
                .HasForeignKey(o => o.BuyerId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(o => o.ProofImage).WithMany().HasForeignKey(o => o.ProofImageId).OnDelete(DeleteBehavior.Restrict);
            e.HasIndex(o => new { o.BuyerId, o.Status });
            e.ToTable(t => t.HasCheckConstraint("CK_Order_Quantity", "[Quantity] > 0"));
        });

        b.Entity<Review>(e =>
        {
            e.Property(r => r.Comment).HasMaxLength(400);
            e.Property(r => r.Reply).HasMaxLength(400);
            e.HasOne(r => r.Order).WithOne(o => o.Review)
                .HasForeignKey<Review>(r => r.OrderId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(r => r.OrderId).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("CK_Review_Rating", "[Rating] BETWEEN 1 AND 5"));
        });

        // Restrict di sisi pengikut/pembeli: SQL Server hanya menerima satu jalur cascade per tabel.
        b.Entity<Follow>(e =>
        {
            e.HasKey(f => new { f.FollowerId, f.SellerId });
            e.HasOne(f => f.Seller).WithMany().HasForeignKey(f => f.SellerId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(f => f.Follower).WithMany().HasForeignKey(f => f.FollowerId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Favorite>(e =>
        {
            e.HasKey(f => new { f.UserId, f.ProductId });
            e.HasOne(f => f.Product).WithMany().HasForeignKey(f => f.ProductId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(f => f.User).WithMany().HasForeignKey(f => f.UserId).OnDelete(DeleteBehavior.Restrict);
        });

        b.Entity<Notification>(e =>
        {
            e.Property(n => n.Title).HasMaxLength(200).IsRequired();
            e.Property(n => n.Text).HasMaxLength(300);
            e.Property(n => n.Url).HasMaxLength(200).IsRequired();
            e.HasOne(n => n.User).WithMany().HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(n => new { n.UserId, n.IsRead });
        });

        // Semua DateTime disimpan sebagai UTC; pastikan Kind-nya UTC saat dibaca kembali.
        var utc = new ValueConverter<DateTime, DateTime>(
            v => v.Kind == DateTimeKind.Utc ? v : v.ToUniversalTime(),
            v => DateTime.SpecifyKind(v, DateTimeKind.Utc));
        foreach (var entity in b.Model.GetEntityTypes())
        foreach (var prop in entity.GetProperties())
            if (prop.ClrType == typeof(DateTime) || prop.ClrType == typeof(DateTime?))
                prop.SetValueConverter(utc);
    }
}
