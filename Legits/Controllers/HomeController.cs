using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Legits.Data;
using Legits.Models;
using Legits.Services;
using Legits.ViewModels;

namespace Legits.Controllers;

public class HomeController(AppDbContext db, ShopService shops, PicksService picks) : AppController
{
    /// <summary>Halaman depan untuk pengunjung baru. Yang sudah masuk langsung ke daftar menu.</summary>
    [HttpGet("")]
    public Task<IActionResult> Front() =>
        // Tautan pencarian lama (/?q=...) tetap sampai ke daftar menu.
        User.Identity?.IsAuthenticated == true || Request.QueryString.HasValue
            ? Task.FromResult<IActionResult>(Redirect("/menu" + Request.QueryString))
            : Landing();

    [HttpGet("tentang")]
    public async Task<IActionResult> Landing()
    {
        var now = Now;
        var open = await BatchService.Running(db.Batches, now).Include(b => b.Product).ThenInclude(p => p.Seller).AsNoTracking()
            .Where(b => !b.Product.IsArchived && b.Reserved < b.Quota).OrderBy(b => b.PickupStartAt).Take(8).ToListAsync();

        // Dikelompokkan per hari ambil (WIB), paling banyak tiga hari.
        return View("Landing", new LandingVm { Days = open.GroupBy(b => Wib.ToWib(b.PickupStartAt).Date).Take(3).ToList(), Now = now });
    }

    [HttpGet("menu")]
    public async Task<IActionResult> Index(string? q, Category? kategori, int? budget, string? urut, string? hari, string? jurusan)
    {
        var now = Now;
        var vm = new BrowseVm { Q = q?.Trim(), Category = kategori, MaxPrice = budget is > 0 ? budget : null, Sort = urut ?? "segera",
            Day = hari is "hari-ini" or "besok" or "nanti" ? hari : null, Now = now,
            Major = string.IsNullOrWhiteSpace(jurusan) ? null : jurusan.Trim() };

        var running = BatchService.Running(db.Batches, now).Where(b => !b.Product.IsArchived);
        var query = running.Include(b => b.Product).ThenInclude(p => p.Seller).AsNoTracking();
        if (!string.IsNullOrWhiteSpace(vm.Q))
            query = query.Where(b => b.Product.Name.Contains(vm.Q) || b.Product.Description.Contains(vm.Q)
                                     || (b.Product.Seller.ShopName ?? b.Product.Seller.FullName).Contains(vm.Q));
        if (vm.Category is not null) query = query.Where(b => b.Product.Category == vm.Category);
        if (vm.MaxPrice is not null) query = query.Where(b => b.Product.Price <= vm.MaxPrice);

        if (vm.Major is not null) query = query.Where(b => b.Product.Seller.Major == vm.Major);
        vm.Majors = (await running.Where(b => b.Product.Seller.Major != null).Select(b => b.Product.Seller.Major!).Distinct().ToListAsync())
            .Order().ToList();

        // Batas hari dihitung dalam WIB, lalu dibandingkan dalam UTC.
        var tomorrow = Wib.ToUtc(Wib.ToWib(now).Date.AddDays(1));
        var dayAfter = tomorrow.AddDays(1);
        query = vm.Day switch
        {
            "hari-ini" => query.Where(b => b.PickupStartAt < tomorrow),
            "besok" => query.Where(b => b.PickupStartAt >= tomorrow && b.PickupStartAt < dayAfter),
            "nanti" => query.Where(b => b.PickupStartAt >= dayAfter),
            _ => query
        };

        query = vm.Sort switch
        {
            "termurah" => query.OrderBy(b => b.Reserved >= b.Quota).ThenBy(b => b.Product.Price),
            "terbaru" => query.OrderBy(b => b.Reserved >= b.Quota).ThenByDescending(b => b.CreatedAt),
            _ => query.OrderBy(b => b.Reserved >= b.Quota).ThenBy(b => b.OrderCloseAt)
        };
        vm.Batches = await query.Take(60).ToListAsync();
        vm.Sales = await shops.GetMenuSalesAsync(vm.Batches.Select(b => b.ProductId));

        // Deretan toko: yang paling banyak menunya di atas. Saat mencari, hanya toko yang muncul di hasil.
        var shopSales = await shops.GetShopSalesAsync(vm.Batches.Select(b => b.Product.SellerId));
        vm.Shops = vm.Batches.GroupBy(b => b.Product.SellerId)
            .Select(g => new ShopTileVm(g.First().Product.Seller, g.Count(b => b.Reserved < b.Quota), shopSales[g.Key]))
            .OrderByDescending(s => s.OpenMenus).ThenBy(s => s.Seller.DisplayShopName).Take(8).ToList();
        return View(vm);
    }

    [HttpGet("menu/{id:int}")]
    public async Task<IActionResult> Product(int id)
    {
        var product = await db.Products.Include(p => p.Seller).AsNoTracking().FirstOrDefaultAsync(p => p.Id == id);
        if (product is null) return NotFound();

        var now = Now;
        var userId = UserIdOrNull;
        var running = await BatchService.Running(db.Batches, now).AsNoTracking()
            .FirstOrDefaultAsync(b => b.ProductId == id);
        var past = await db.Batches.AsNoTracking()
            .Where(b => b.ProductId == id && (b.IsCancelled || b.OrderCloseAt <= now))
            .OrderByDescending(b => b.OrderCloseAt).Take(5).ToListAsync();
        var reviews = await db.Reviews.Include(r => r.Order).ThenInclude(o => o.Buyer).AsNoTracking()
            .Where(r => r.Order.Batch.ProductId == id)
            .OrderByDescending(r => r.CreatedAt).Take(20).ToListAsync();

        Order? mine = null;
        if (userId is not null && running is not null)
            mine = await db.Orders.Include(o => o.Batch).AsNoTracking()
                .Where(o => o.BatchId == running.Id && o.BuyerId == userId && o.Status != OrderStatus.Cancelled)
                .OrderByDescending(o => o.CreatedAt).FirstOrDefaultAsync();

        // Menu lain yang masih bisa dipesan: dari toko yang sama, lalu dari toko lain.
        var others = BatchService.Running(db.Batches, now).Include(b => b.Product).ThenInclude(p => p.Seller).AsNoTracking()
            .Where(b => b.ProductId != id && !b.Product.IsArchived && b.Reserved < b.Quota).OrderBy(b => b.OrderCloseAt);
        var sameShop = await others.Where(b => b.Product.SellerId == product.SellerId).Take(4).ToListAsync();
        var otherShops = await others.Where(b => b.Product.SellerId != product.SellerId).Take(4).ToListAsync();

        return View(new ProductDetailVm
        {
            Product = product,
            SellerStats = await shops.GetStatsAsync(product.SellerId),
            RunningBatch = running,
            PastBatches = past,
            Reviews = reviews,
            SameShop = sameShop,
            OtherShops = otherShops,
            Sales = await shops.GetMenuSalesAsync(sameShop.Concat(otherShops).Select(b => b.ProductId).Append(id)),
            MyActiveOrder = mine,
            IsOwner = userId == product.SellerId,
            IsFavorite = (await picks.FavoriteIdsAsync(userId)).Contains(id),
            Form = new OrderFormVm { BatchId = running?.Id ?? 0 },
            Now = now
        });
    }

    [HttpGet("toko/{id}")]
    public async Task<IActionResult> Shop(string id)
    {
        var seller = await db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == id);
        if (seller is null) return NotFound();
        var now = Now;
        var products = await db.Products.AsNoTracking()
            .Where(p => p.SellerId == id && !p.IsArchived).OrderBy(p => p.Name).ToListAsync();
        if (products.Count == 0 && seller.Id != UserIdOrNull) return NotFound();

        var running = await BatchService.Running(db.Batches, now).AsNoTracking()
            .Where(b => b.Product.SellerId == id).ToListAsync();
        var reviews = await db.Reviews.Include(r => r.Order).ThenInclude(o => o.Buyer)
            .Include(r => r.Order).ThenInclude(o => o.Batch).ThenInclude(b => b.Product).AsNoTracking()
            .Where(r => r.Order.Batch.Product.SellerId == id)
            .OrderByDescending(r => r.CreatedAt).Take(12).ToListAsync();

        return View(new ShopVm
        {
            Seller = seller,
            Followers = await db.Follows.CountAsync(f => f.SellerId == id),
            IsFollowing = (await picks.FollowedIdsAsync(UserIdOrNull)).Contains(id),
            Stats = await shops.GetStatsAsync(id),
            Products = products,
            RunningBatches = running.GroupBy(b => b.ProductId).ToDictionary(g => g.Key, g => g.First()),
            Reviews = reviews,
            Sales = await shops.GetMenuSalesAsync(products.Select(p => p.Id)),
            Now = now
        });
    }

    [HttpGet("img/{id:guid}")]
    [ResponseCache(Duration = 60 * 60 * 24 * 30, Location = ResponseCacheLocation.Any)]
    public async Task<IActionResult> Image(Guid id)
    {
        // Id foto selalu baru setiap upload, jadi aman di-cache lama.
        var img = await db.Images.AsNoTracking()
            .Where(i => i.Id == id && !i.IsPrivate).Select(i => new { i.Data, i.ContentType }).FirstOrDefaultAsync();
        return img is null ? NotFound() : File(img.Data, img.ContentType);
    }

    // [Route] (bukan HttpGet) supaya halaman error juga muncul untuk request POST yang gagal.
    [Route("error")]
    [Route("error/{code:int}")]
    public IActionResult Error(int? code)
    {
        var status = code is >= 400 and <= 599 ? code.Value : code is null ? 500 : 404;
        Response.StatusCode = status;
        ViewData["Code"] = status;
        return View("Error");
    }
}
