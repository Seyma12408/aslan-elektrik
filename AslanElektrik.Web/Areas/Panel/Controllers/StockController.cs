using System.Text;
using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Areas.Panel.Controllers;

public record OrderLine(Product Product, StockLocation? Location, decimal Current, decimal Min, decimal Suggested);

[Route("panel/stok")]
public class StockController(AppDbContext db, StockService stock) : PanelController
{
    private Task<List<StockLocation>> Locations(bool all = false) =>
        db.StockLocations.Include(l => l.AssignedUser).Where(l => all || l.IsActive).OrderBy(l => l.Kind == LocationKind.Arac).ThenBy(l => l.Sort).ThenBy(l => l.Name).ToListAsync();

    public static readonly string[] DefaultCategories = ["Kablo", "Anahtar & Priz", "Sigorta & Pano", "Aydınlatma", "Boru & Kanal", "Topraklama", "Zayıf Akım", "Sarf", "Diğer"];

    private async Task Lookups()
    {
        ViewData["Locations"] = await Locations();
        var used = await db.Products.Where(p => p.Category != null && p.IsActive).Select(p => p.Category!).Distinct().ToListAsync();
        ViewData["CategoryOptions"] = DefaultCategories.Concat(used).Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(c => c).ToList();
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, string? kategori, bool kritik = false, bool arsiv = false)
    {
        var query = db.Products.Include(p => p.Levels).Where(p => p.IsActive != arsiv);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var like = $"%{q.Trim()}%";
            var codes = AslanElektrik.Web.Areas.Depo.Controllers.DepoController.BarcodeVariants(q);
            query = query.Where(p => (p.Barcode != null && codes.Contains(p.Barcode)) || EF.Functions.ILike(p.Name, like) || (p.Brand != null && EF.Functions.ILike(p.Brand, like)) || (p.Shelf != null && EF.Functions.ILike(p.Shelf, like)));
        }
        if (!string.IsNullOrEmpty(kategori)) query = query.Where(p => p.Category == kategori);
        var list = await query.OrderBy(p => p.Name).ToListAsync();
        if (kritik) list = list.Where(p => p.MinStock > 0 && p.TotalStock <= p.MinStock).ToList();
        await Lookups();
        ViewData["Categories"] = await db.Products.Where(p => p.Category != null && p.IsActive).Select(p => p.Category!).Distinct().OrderBy(c => c).ToListAsync();
        ViewData["Q"] = q; ViewData["Category"] = kategori; ViewData["Critical"] = kritik; ViewData["Archive"] = arsiv;
        ViewData["ArchivedCount"] = await db.Products.CountAsync(p => !p.IsActive);
        ViewData["Value"] = list.Sum(p => p.TotalStock * (p.BuyPrice ?? 0));
        ViewData["Title"] = "Stok & Malzeme";
        return View(list);
    }

    /// <summary>Panelden barkodla stok giriş / çıkış / sayım / aktarma (USB okuyucu veya kamera).</summary>
    [HttpGet("barkod")]
    public async Task<IActionResult> Scan(int? konum)
    {
        var locs = await Locations();
        if (locs.Count == 0) { Error("Önce bir stok yeri tanımlayın."); return Redirect("/panel/stok/konumlar"); }
        int loc;
        if (konum is int k && locs.Any(l => l.Id == k))
        {
            loc = k;
            Response.Cookies.Append("ae_loc", k.ToString(), new CookieOptions { MaxAge = TimeSpan.FromDays(180), HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps });
        }
        else loc = int.TryParse(Request.Cookies["ae_loc"], out var c) && locs.Any(l => l.Id == c) ? c : locs[0].Id;
        ViewData["Locations"] = locs;
        ViewData["LocationId"] = loc;
        ViewData["Recent"] = await db.StockMovements.Include(m => m.Product).Include(m => m.Location)
            .OrderByDescending(m => m.Id).Take(10).ToListAsync();
        ViewData["RecentTitle"] = "Son stok hareketleri";
        ViewData["Title"] = "Barkodla stok";
        return View();
    }

    [HttpGet("urun/yeni")]
    public async Task<IActionResult> Create(string? barkod)
    {
        await Lookups();
        ViewData["Title"] = "Yeni ürün";
        return View("Edit", new Product { Barcode = barkod });
    }

    [HttpPost("urun/yeni")]
    public async Task<IActionResult> Create(Product form, decimal? initialQty, int? initialLocation)
    {
        var p = new Product();
        if (!await Bind(p)) { await Lookups(); ViewData["Title"] = "Yeni ürün"; return View("Edit", p); }
        await using var tx = await db.Database.BeginTransactionAsync();
        db.Products.Add(p);
        await db.SaveChangesAsync();
        if (initialQty > 0)
        {
            await stock.ApplyAsync(p.Id, initialLocation ?? await stock.DefaultLocationIdAsync(), MovementType.Giris, initialQty.Value, UserId, "Açılış stoğu");
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();
        Success("Ürün eklendi.");
        return Redirect($"/panel/stok/urun/{p.Id}");
    }

    [HttpGet("urun/{id:int}/duzenle")]
    public async Task<IActionResult> Edit(int id)
    {
        var p = await db.Products.FindAsync(id);
        if (p is null) return NotFound();
        await Lookups();
        ViewData["Title"] = $"{p.Name} düzenle";
        return View(p);
    }

    [HttpPost("urun/{id:int}/duzenle")]
    public async Task<IActionResult> Edit(int id, Product form)
    {
        var p = await db.Products.FindAsync(id);
        if (p is null) return NotFound();
        if (!await Bind(p)) { await Lookups(); ViewData["Title"] = $"{p.Name} düzenle"; return View(p); }
        p.UpdatedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        Success("Ürün güncellendi.");
        return Redirect($"/panel/stok/urun/{id}");
    }

    private async Task<bool> Bind(Product p)
    {
        await TryUpdateModelAsync(p, "", x => x.Barcode, x => x.Name, x => x.Brand, x => x.Category, x => x.Unit, x => x.MinStock,
            x => x.BuyPrice, x => x.SellPrice, x => x.Shelf, x => x.Note);
        ModelState.Remove("Levels");
        p.Name = p.Name?.Trim() ?? "";
        p.Barcode = string.IsNullOrWhiteSpace(p.Barcode) ? null : p.Barcode.Trim();
        p.Unit = string.IsNullOrWhiteSpace(p.Unit) ? "adet" : p.Unit.Trim();
        if (p.Name.Length == 0) ModelState.AddModelError(nameof(p.Name), "Ürün adı gerekli.");
        if (p.Barcode != null && await db.Products.AnyAsync(x => x.Barcode == p.Barcode && x.Id != p.Id))
            ModelState.AddModelError(nameof(p.Barcode), "Bu barkod başka bir üründe kayıtlı.");
        if (p.MinStock < 0 || p.BuyPrice < 0 || p.SellPrice < 0) ModelState.AddModelError("", "Değerler negatif olamaz.");
        return ModelState.IsValid;
    }

    [HttpGet("urun/{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var p = await db.Products.Include(x => x.Levels).ThenInclude(l => l.Location).FirstOrDefaultAsync(x => x.Id == id);
        if (p is null) return NotFound();
        await Lookups();
        ViewData["Movements"] = await db.StockMovements.Include(m => m.Location).Include(m => m.User).Include(m => m.Job)
            .Where(m => m.ProductId == id).OrderByDescending(m => m.Id).Take(100).ToListAsync();
        ViewData["Title"] = p.Name;
        return View(p);
    }

    [HttpPost("urun/{id:int}/hareket")]
    public async Task<IActionResult> Move(int id, MovementType type, int locationId, int? toLocationId, decimal qty, string? note, bool force = false)
    {
        try
        {
            await using var tx = await db.Database.BeginTransactionAsync();
            if (type == MovementType.Transfer)
            {
                if (toLocationId is null) throw new StockException("Hedef konumu seçin.");
                await stock.TransferAsync(id, locationId, toLocationId.Value, qty, UserId, note);
            }
            else await stock.ApplyAsync(id, locationId, type, qty, UserId, note?.Trim(), force: force);
            await db.SaveChangesAsync();
            await tx.CommitAsync();
            Success($"{Tr.Label(type)} kaydedildi.");
        }
        catch (StockException ex) { Error(ex.Message + (ex.NeedsForce ? " (Yine de yapmak için “eksiye düşsün” işaretleyin.)" : "")); }
        catch (DbUpdateConcurrencyException) { Error("Stok aynı anda başka biri tarafından değiştirildi; tekrar deneyin."); }
        return Redirect($"/panel/stok/urun/{id}");
    }

    [HttpPost("urun/{id:int}/seviye")]
    public async Task<IActionResult> SetMin(int id, int locationId, decimal? minQty)
    {
        var level = await db.StockLevels.FindAsync(id, locationId);
        if (level is null) { level = new StockLevel { ProductId = id, LocationId = locationId }; db.StockLevels.Add(level); }
        level.MinQty = minQty is > 0 ? minQty : null;
        await db.SaveChangesAsync();
        Success("Konum kritik seviyesi kaydedildi.");
        return Redirect($"/panel/stok/urun/{id}");
    }

    /// <summary>Arşivle: listeden kalkar, hareket geçmişi ve işlerdeki kayıtlar korunur. Geri alınabilir.</summary>
    [HttpPost("urun/{id:int}/arsivle")]
    public async Task<IActionResult> Archive(int id)
    {
        var p = await db.Products.FindAsync(id);
        if (p is null) return NotFound();
        p.IsActive = false;
        await db.SaveChangesAsync();
        Success($"“{p.Name}” arşivlendi. Stok listesinde “Arşiv” bölümünden geri alabilirsiniz.");
        return Redirect("/panel/stok");
    }

    [HttpPost("urun/{id:int}/geri-al")]
    public async Task<IActionResult> Restore(int id)
    {
        var p = await db.Products.FindAsync(id);
        if (p is null) return NotFound();
        p.IsActive = true;
        await db.SaveChangesAsync();
        Success($"“{p.Name}” arşivden çıkarıldı.");
        return Redirect($"/panel/stok/urun/{id}");
    }

    /// <summary>Kalıcı silme: ürün, stok seviyeleri ve hareket geçmişi silinir. İş emirlerindeki malzeme satırları adıyla kalır.</summary>
    [HttpPost("urun/{id:int}/sil")]
    public async Task<IActionResult> Delete(int id)
    {
        var p = await db.Products.FindAsync(id);
        if (p is null) return NotFound();
        await using var tx = await db.Database.BeginTransactionAsync();
        await db.StockMovements.Where(m => m.ProductId == id).ExecuteDeleteAsync();
        await db.StockLevels.Where(l => l.ProductId == id).ExecuteDeleteAsync();
        await db.JobMaterials.Where(m => m.ProductId == id).ExecuteUpdateAsync(x => x.SetProperty(m => m.ProductId, (int?)null));
        await db.QuoteItems.Where(i => i.ProductId == id).ExecuteUpdateAsync(x => x.SetProperty(i => i.ProductId, (int?)null));
        db.Products.Remove(p);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        Success($"“{p.Name}” kalıcı olarak silindi.");
        return Redirect("/panel/stok");
    }

    /* ---------- Barkod etiketleri ---------- */
    [HttpGet("etiketler")]
    public async Task<IActionResult> Labels(string? q, string? kategori, int? id, int adet = 1)
    {
        var query = db.Products.Where(p => p.IsActive && p.Barcode != null);
        if (id is int pid) query = query.Where(p => p.Id == pid);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var like = $"%{q.Trim()}%";
            var codes = AslanElektrik.Web.Areas.Depo.Controllers.DepoController.BarcodeVariants(q);
            query = query.Where(p => (p.Barcode != null && codes.Contains(p.Barcode)) || EF.Functions.ILike(p.Name, like) || (p.Brand != null && EF.Functions.ILike(p.Brand, like)));
        }
        if (!string.IsNullOrEmpty(kategori)) query = query.Where(p => p.Category == kategori);
        ViewData["Copies"] = Math.Clamp(adet, 1, 50);
        ViewData["WithoutBarcode"] = await db.Products.CountAsync(p => p.IsActive && p.Barcode == null);
        return View(await query.OrderBy(p => p.Category).ThenBy(p => p.Name).Take(500).ToListAsync());
    }

    /// <summary>Barkodu olmayan ürünlere mağaza içi EAN-13 barkod verir (etiket basabilmek için).</summary>
    [HttpPost("barkod-ata")]
    public async Task<IActionResult> AssignBarcodes()
    {
        var list = await db.Products.Where(p => p.IsActive && p.Barcode == null).ToListAsync();
        var used = (await db.Products.Where(p => p.Barcode != null && p.Barcode.StartsWith("2990")).Select(p => p.Barcode!).ToListAsync()).ToHashSet();
        foreach (var p in list)
        {
            for (var n = p.Id; ; n += 100_000)
            {
                var twelve = "2990" + n.ToString("00000000");
                var code = twelve + BarcodeSvg.Ean13Check(twelve);
                if (used.Add(code)) { p.Barcode = code; break; }
            }
        }
        await db.SaveChangesAsync();
        Success($"{list.Count} ürüne barkod verildi.");
        return Redirect("/panel/stok/etiketler");
    }

    /* ---------- Konumlar: depo ve servis araçları ---------- */
    [HttpGet("konumlar")]
    public async Task<IActionResult> LocationsPage()
    {
        ViewData["Users"] = await db.Users.Where(u => u.IsActive).OrderBy(u => u.FullName).ToListAsync();
        ViewData["Counts"] = await db.StockLevels.Where(l => l.Qty != 0).GroupBy(l => l.LocationId).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C);
        ViewData["Title"] = "Depo & araçlar";
        return View("Locations", await Locations(all: true));
    }

    [HttpPost("konumlar")]
    public async Task<IActionResult> SaveLocation(int? id, string name, LocationKind kind, string? plate, string? vehicle, string? assignedUserId, int sort, bool isActive = true)
    {
        if (string.IsNullOrWhiteSpace(name)) { Error("Ad gerekli."); return Redirect("/panel/stok/konumlar"); }
        var l = id is int lid ? await db.StockLocations.FindAsync(lid) : null;
        if (l is null) { l = new StockLocation(); db.StockLocations.Add(l); }
        l.Name = name.Trim();
        l.Kind = kind;
        l.Plate = plate?.Trim().ToUpperInvariant();
        l.Vehicle = vehicle?.Trim();
        l.AssignedUserId = string.IsNullOrEmpty(assignedUserId) ? null : assignedUserId;
        l.Sort = sort;
        l.IsActive = isActive;
        if (!l.IsActive && !await db.StockLocations.AnyAsync(x => x.IsActive && x.Id != l.Id))
        {
            Error("En az bir etkin stok yeri kalmalı.");
            return Redirect("/panel/stok/konumlar");
        }
        await db.SaveChangesAsync();
        Success("Stok yeri kaydedildi.");
        return Redirect("/panel/stok/konumlar");
    }

    [HttpPost("konumlar/{id:int}/sil")]
    public async Task<IActionResult> DeleteLocation(int id)
    {
        var l = await db.StockLocations.FindAsync(id);
        if (l is null) return NotFound();
        if (!await db.StockLocations.AnyAsync(x => x.IsActive && x.Id != id)) { Error("En az bir etkin stok yeri kalmalı."); return Redirect("/panel/stok/konumlar"); }
        if (await db.StockLevels.AnyAsync(x => x.LocationId == id && x.Qty != 0))
        {
            Error($"“{l.Name}” içinde hâlâ malzeme var. Önce malzemeyi başka bir yere aktarın ya da sayımla sıfırlayın.");
            return Redirect("/panel/stok/konumlar");
        }
        if (await db.StockMovements.AnyAsync(m => m.LocationId == id))
        {
            l.IsActive = false;
            await db.SaveChangesAsync();
            Success($"“{l.Name}” geçmiş hareketleri olduğu için silinmedi, pasif yapıldı (listelerde görünmez).");
            return Redirect("/panel/stok/konumlar");
        }
        await db.StockLevels.Where(x => x.LocationId == id).ExecuteDeleteAsync();
        db.StockLocations.Remove(l);
        await db.SaveChangesAsync();
        Success($"“{l.Name}” silindi.");
        return Redirect("/panel/stok/konumlar");
    }

    /* ---------- Hareketler ---------- */
    [HttpGet("hareketler")]
    public async Task<IActionResult> Movements(int? konum, MovementType? tur, DateOnly? bas, DateOnly? bit, int sayfa = 1)
    {
        var q = db.StockMovements.Include(m => m.Product).Include(m => m.Location).Include(m => m.User).Include(m => m.Job).AsQueryable();
        if (konum != null) q = q.Where(m => m.LocationId == konum);
        if (tur != null) q = q.Where(m => m.Type == tur);
        if (bas != null) { var f = Tr.DayStartUtc(bas.Value); q = q.Where(m => m.CreatedAt >= f); }
        if (bit != null) { var t = Tr.DayStartUtc(bit.Value.AddDays(1)); q = q.Where(m => m.CreatedAt < t); }
        var total = await q.CountAsync();
        var page = Math.Max(1, sayfa);
        ViewData["Locations"] = await Locations(all: true);
        ViewData["Pager"] = (page, Math.Max(1, (int)Math.Ceiling(total / 50.0)));
        ViewData["F"] = (konum, tur, bas, bit);
        ViewData["Title"] = "Stok hareketleri";
        return View(await q.OrderByDescending(m => m.Id).Skip((page - 1) * 50).Take(50).ToListAsync());
    }

    /* ---------- Sipariş listesi ---------- */
    private async Task<List<OrderLine>> OrderLinesAsync()
    {
        var products = await db.Products.Include(p => p.Levels).ThenInclude(l => l.Location).Where(p => p.IsActive).ToListAsync();
        var lines = new List<OrderLine>();
        foreach (var p in products)
        {
            if (p.MinStock > 0 && p.TotalStock <= p.MinStock)
                lines.Add(new OrderLine(p, null, p.TotalStock, p.MinStock, Math.Max(p.MinStock * 2 - p.TotalStock, p.MinStock)));
            // Araç/konum bazlı kritik seviye: depodan tamamlanacak miktar
            foreach (var l in p.Levels.Where(l => l.MinQty > 0 && l.Qty < l.MinQty && l.Location!.IsActive))
                lines.Add(new OrderLine(p, l.Location, l.Qty, l.MinQty!.Value, l.MinQty.Value - l.Qty));
        }
        return lines.OrderBy(l => l.Location != null).ThenBy(l => l.Product.Name).ToList();
    }

    [HttpGet("siparis")]
    public async Task<IActionResult> OrderList()
    {
        ViewData["Title"] = "Sipariş listesi";
        return View(await OrderLinesAsync());
    }

    [HttpGet("siparis.csv")]
    public async Task<IActionResult> OrderCsv()
    {
        var sb = new StringBuilder("Ürün;Barkod;Marka;Konum;Mevcut;Kritik;Önerilen;Birim;Alış fiyatı\n");
        foreach (var l in (await OrderLinesAsync()).Where(l => l.Location == null))
            sb.AppendLine(string.Join(";", new[] { l.Product.Name, l.Product.Barcode, l.Product.Brand, "Toplam", Tr.Num(l.Current), Tr.Num(l.Min), Tr.Num(l.Suggested), l.Product.Unit, Tr.Num(l.Product.BuyPrice) }.Select(CustomersController.Csv)));
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv", $"siparis-{Tr.Today:yyyyMMdd}.csv");
    }

    [HttpGet("csv")]
    public async Task<IActionResult> Csv()
    {
        var locs = await Locations();
        var products = await db.Products.Include(p => p.Levels).Where(p => p.IsActive).OrderBy(p => p.Name).ToListAsync();
        var sb = new StringBuilder("Barkod;Ürün;Marka;Kategori;Raf;Birim;Toplam;" + string.Join(";", locs.Select(l => CustomersController.Csv(l.Name))) + ";Kritik;Alış;Satış\n");
        foreach (var p in products)
        {
            var cells = new List<string?> { p.Barcode, p.Name, p.Brand, p.Category, p.Shelf, p.Unit, Tr.Num(p.TotalStock) };
            cells.AddRange(locs.Select(l => Tr.Num(p.Levels.FirstOrDefault(x => x.LocationId == l.Id)?.Qty ?? 0)));
            cells.AddRange([Tr.Num(p.MinStock), Tr.Num(p.BuyPrice), Tr.Num(p.SellPrice)]);
            sb.AppendLine(string.Join(";", cells.Select(CustomersController.Csv)));
        }
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv", $"stok-{Tr.Today:yyyyMMdd}.csv");
    }
}
