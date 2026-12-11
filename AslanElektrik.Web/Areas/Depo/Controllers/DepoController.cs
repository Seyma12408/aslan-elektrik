using System.Security.Claims;
using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Areas.Depo.Controllers;

public record MoveApiRequest(int ProductId, int LocationId, string Type, decimal Qty, string? Note, bool Force, int? JobId, int? ToLocationId);
public record LinkBarcodeRequest(string Barcode);
public record QuickProductRequest(string Barcode, string Name, string? Unit, decimal? SellPrice, string? Category, decimal? InitialQty, int? LocationId);
public record PositionRequest(double Lat, double Lng);

/// <summary>
/// depo.aslanerogluelektrik.com — telefonda çalışan saha ve depo uygulaması:
/// barkodla stok giriş/çıkış/sayım, teknisyenin günlük işleri, fotoğraf/ölçüm/imza.
/// </summary>
[Area("Depo"), Authorize, Route("depo")]
public class DepoController(AppDbContext db, StockService stock, JobService jobs, SignInManager<AppUser> signIn, UserManager<AppUser> users) : Controller
{
    private const string LocCookie = "ae_loc";
    private string UserId => User.FindFirstValue(ClaimTypes.NameIdentifier)!;
    private bool IsOffice => User.IsInRole(Roles.Yonetici) || User.IsInRole(Roles.Ofis);

    /* ---------- Giriş ---------- */
    [AllowAnonymous, HttpGet("giris")]
    public IActionResult Login(string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated == true) return Redirect("/depo");
        ViewData["ReturnUrl"] = returnUrl;
        return View();
    }

    [AllowAnonymous, HttpPost("giris"), EnableRateLimiting("login")]
    public async Task<IActionResult> Login(string username, string password, string? returnUrl)
    {
        ViewData["ReturnUrl"] = returnUrl;
        var user = await users.FindByNameAsync((username ?? "").Trim().ToLowerInvariant());
        if (user is null || !user.IsActive) { ViewData["Error"] = "Kullanıcı adı veya şifre hatalı."; return View(); }
        var r = await signIn.PasswordSignInAsync(user, password ?? "", isPersistent: true, lockoutOnFailure: true);
        if (r.IsLockedOut) { ViewData["Error"] = "Çok fazla hatalı deneme. 15 dakika sonra tekrar deneyin."; return View(); }
        if (!r.Succeeded) { ViewData["Error"] = "Kullanıcı adı veya şifre hatalı."; return View(); }
        return Redirect(!string.IsNullOrEmpty(returnUrl) && Url.IsLocalUrl(returnUrl) ? returnUrl : "/depo");
    }

    [HttpPost("cikis")]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return Redirect("/depo/giris");
    }

    [AllowAnonymous, HttpGet("manifest.webmanifest")]
    public IActionResult Manifest() => new ContentResult
    {
        ContentType = "application/manifest+json",
        Content = """
        {"name":"Aslaneroğlu Saha & Depo","short_name":"Aslan Depo","start_url":"/depo","scope":"/depo","display":"standalone",
         "background_color":"#0b1526","theme_color":"#0b1526","lang":"tr",
         "icons":[{"src":"/img/icon-192.png","sizes":"192x192","type":"image/png"},{"src":"/img/logo.png","sizes":"512x512","type":"image/png"}]}
        """,
    };

    /* ---------- Ortak ---------- */
    private async Task<List<StockLocation>> LocationsAsync() =>
        await db.StockLocations.Where(l => l.IsActive).OrderBy(l => l.Kind == LocationKind.Arac).ThenBy(l => l.Sort).ThenBy(l => l.Name).ToListAsync();

    /// <summary>Seçili stok yeri: çerez → kullanıcıya atanmış araç → varsayılan depo.</summary>
    private async Task<int> CurrentLocationAsync(List<StockLocation> locs)
    {
        if (int.TryParse(Request.Cookies[LocCookie], out var id) && locs.Any(l => l.Id == id)) return id;
        return locs.FirstOrDefault(l => l.AssignedUserId == UserId)?.Id ?? locs.First().Id;
    }

    private async Task<Job?> MyJobAsync(int id, bool full = false)
    {
        var q = full ? jobs.Full() : db.Jobs.Include(j => j.Customer);
        var job = await q.FirstOrDefaultAsync(j => j.Id == id);
        if (job is null) return null;
        return IsOffice || job.TechnicianId == UserId ? job : null;
    }

    /* ---------- Ana ekran ---------- */
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var today = Tr.Today;
        var from = Tr.DayStartUtc(today);
        var to = Tr.DayStartUtc(today.AddDays(1));
        var me = await db.Users.FindAsync(UserId);
        ViewData["Me"] = me;
        ViewData["Today"] = await db.Jobs.Include(j => j.Customer)
            .Where(j => j.TechnicianId == UserId && j.Status != JobStatus.Iptal
                && ((j.ScheduledStart >= from && j.ScheduledStart < to) || j.Status == JobStatus.Yolda || j.Status == JobStatus.Sahada))
            .OrderBy(j => j.ScheduledStart).ToListAsync();
        var locs = await LocationsAsync();
        var loc = await CurrentLocationAsync(locs);
        ViewData["Location"] = locs.First(l => l.Id == loc);
        ViewData["LowCount"] = await db.StockLevels.CountAsync(l => l.LocationId == loc && l.MinQty != null && l.Qty < l.MinQty);
        ViewData["Title"] = "Saha & Depo";
        return View();
    }

    /* ---------- Barkod ---------- */
    [HttpGet("tara")]
    public async Task<IActionResult> Scan(int? konum, int? @is)
    {
        var locs = await LocationsAsync();
        if (konum is int k && locs.Any(l => l.Id == k))
            Response.Cookies.Append(LocCookie, k.ToString(), new CookieOptions { MaxAge = TimeSpan.FromDays(180), HttpOnly = true, SameSite = SameSiteMode.Lax, Secure = Request.IsHttps });
        ViewData["Locations"] = locs;
        ViewData["LocationId"] = konum is int kk && locs.Any(l => l.Id == kk) ? kk : await CurrentLocationAsync(locs);
        if (@is is int jid) ViewData["Job"] = await MyJobAsync(jid);
        ViewData["Recent"] = await db.StockMovements.Include(m => m.Product).Include(m => m.Location)
            .Where(m => m.UserId == UserId).OrderByDescending(m => m.Id).Take(8).ToListAsync();
        ViewData["Title"] = "Barkod okut";
        return View();
    }

    private async Task<object> ProductDtoAsync(Product p, int locationId)
    {
        var here = p.Levels.FirstOrDefault(l => l.LocationId == locationId);
        var hereMin = here?.MinQty ?? 0;
        var recent = await db.StockMovements.Include(m => m.Location).Include(m => m.User)
            .Where(m => m.ProductId == p.Id).OrderByDescending(m => m.Id).Take(4).ToListAsync();
        return new
        {
            id = p.Id, name = p.Name, barcode = p.Barcode, brand = p.Brand, category = p.Category, unit = p.Unit, shelf = p.Shelf,
            sellPrice = p.SellPrice, minStock = p.MinStock, total = p.TotalStock,
            here = here?.Qty ?? 0,
            lowTotal = p.MinStock > 0 && p.TotalStock <= p.MinStock,
            lowHere = hereMin > 0 && (here?.Qty ?? 0) < hereMin,
            hereName = LocName(p.Levels.FirstOrDefault(l => l.LocationId == locationId)?.Location) ?? (await db.StockLocations.FindAsync(locationId) is { } hl ? LocName(hl) : null),
            levels = p.Levels.Where(l => l.Qty != 0 && l.Location != null).OrderBy(l => l.Location!.Kind == LocationKind.Arac).ThenBy(l => l.Location!.Sort)
                .Select(l => new { id = l.LocationId, name = LocName(l.Location), qty = l.Qty, vehicle = l.Location!.Kind == LocationKind.Arac }),
            recent = recent.Select(m => new
            {
                type = Tr.Label(m.Type), qty = m.Qty, after = m.QtyAfter, location = m.Location?.Name,
                user = m.User?.FullName ?? m.User?.UserName, ago = Tr.Ago(m.CreatedAt), note = m.Note,
            }),
        };
    }

    private static string? LocName(StockLocation? l) =>
        l is null ? null : l.Kind == LocationKind.Arac && !string.IsNullOrWhiteSpace(l.Plate) && !l.Name.Contains(l.Plate) ? $"{l.Name} ({l.Plate})" : l.Name;

    /// <summary>Aynı ürünün barkodu okuyucuya göre 12 haneli (UPC-A) ya da başında 0 olan 13 haneli (EAN-13) gelebilir.</summary>
    public static string[] BarcodeVariants(string? code)
    {
        var c = (code ?? "").Trim();
        if (c.Length == 0) return [];
        if (c.Length == 12 && c.All(char.IsAsciiDigit)) return [c, "0" + c];
        if (c.Length == 13 && c[0] == '0' && c.All(char.IsAsciiDigit)) return [c, c[1..]];
        return [c];
    }

    [HttpGet("api/urun")]
    public async Task<IActionResult> FindProduct(string? barkod, int? id, int konum)
    {
        var q = db.Products.Include(p => p.Levels).ThenInclude(l => l.Location);
        var codes = BarcodeVariants(barkod);
        var p = id is int pid ? await q.FirstOrDefaultAsync(x => x.Id == pid && x.IsActive)
            : codes.Length == 0 ? null : await q.Where(x => x.Barcode != null && codes.Contains(x.Barcode)).OrderByDescending(x => x.IsActive).FirstOrDefaultAsync();
        if (p is null) return NotFound(new { error = "Bu barkod kayıtlı değil." });
        // Arşivlenmiş ürün: "yeni ürün" sanılıp aynı barkodla ikinci kez açılmaya çalışılmasın
        if (!p.IsActive) return Json(new { archived = true, id = p.Id, name = p.Name, barcode = p.Barcode, canRestore = IsOffice });
        return Json(await ProductDtoAsync(p, konum));
    }

    /// <summary>Arşivdeki ürünü yeniden kullanıma alır (yönetici / ofis).</summary>
    [HttpPost("api/urun/{id:int}/geri-al")]
    public async Task<IActionResult> RestoreProduct(int id)
    {
        if (!IsOffice) return StatusCode(403, new { error = "Arşivdeki ürünü yalnızca ofis geri alabilir." });
        var p = await db.Products.FindAsync(id);
        if (p is null) return NotFound(new { error = "Ürün bulunamadı." });
        p.IsActive = true;
        await db.SaveChangesAsync();
        return Json(new { id = p.Id });
    }

    /// <summary>Okutulan (kayıtsız) barkodu mevcut bir ürüne bağlar: barkodu olmayan ürünler böylece okutulabilir hale gelir.</summary>
    [HttpPost("api/urun/{id:int}/barkod")]
    public async Task<IActionResult> LinkBarcode(int id, [FromBody] LinkBarcodeRequest req)
    {
        var code = req.Barcode?.Trim() ?? "";
        if (code.Length < 3 || code.Length > 64) return BadRequest(new { error = "Geçersiz barkod." });
        var p = await db.Products.FirstOrDefaultAsync(x => x.Id == id && x.IsActive);
        if (p is null) return NotFound(new { error = "Ürün bulunamadı." });
        var codes = BarcodeVariants(code);
        var other = await db.Products.Where(x => x.Id != id && x.Barcode != null && codes.Contains(x.Barcode)).Select(x => x.Name).FirstOrDefaultAsync();
        if (other != null) return Conflict(new { error = $"Bu barkod zaten “{other}” ürününde kayıtlı." });
        if (!string.IsNullOrWhiteSpace(p.Barcode) && !IsOffice)
            return StatusCode(403, new { error = $"“{p.Name}” ürününün zaten bir barkodu var ({p.Barcode}). Değiştirmek için ofise bildirin." });
        p.Barcode = code;
        await db.SaveChangesAsync();
        return Json(new { id = p.Id });
    }

    [HttpGet("api/ara")]
    public async Task<IActionResult> SearchProducts(string? q)
    {
        if (string.IsNullOrWhiteSpace(q) || q.Trim().Length < 2) return Json(Array.Empty<object>());
        var like = $"%{q.Trim()}%";
        var codes = BarcodeVariants(q);
        return Json(await db.Products.Where(p => p.IsActive && (EF.Functions.ILike(p.Name, like) || (p.Brand != null && EF.Functions.ILike(p.Brand, like))
                || (p.Barcode != null && (codes.Contains(p.Barcode) || EF.Functions.ILike(p.Barcode, like)))))
            .OrderBy(p => p.Name).Take(12)
            .Select(p => new { id = p.Id, name = p.Name, barcode = p.Barcode, unit = p.Unit, brand = p.Brand, total = p.Levels.Sum(l => l.Qty) }).ToListAsync());
    }

    [HttpPost("api/urun")]
    public async Task<IActionResult> QuickProduct([FromBody] QuickProductRequest req)
    {
        var name = req.Name?.Trim() ?? "";
        var code = req.Barcode?.Trim() ?? "";
        if (name.Length < 2 || code.Length < 3 || code.Length > 64) return BadRequest(new { error = "Ürün adı ve barkod gerekli." });
        var codes = BarcodeVariants(code);
        if (await db.Products.AnyAsync(p => p.Barcode != null && codes.Contains(p.Barcode))) return Conflict(new { error = "Bu barkod zaten kayıtlı (arşivdeki bir üründe olabilir)." });
        if (req.SellPrice < 0 || req.InitialQty < 0) return BadRequest(new { error = "Değerler negatif olamaz." });
        var unit = string.IsNullOrWhiteSpace(req.Unit) ? "adet" : req.Unit.Trim();
        var p = new Product
        {
            Name = name.Length > 200 ? name[..200] : name, Barcode = code, Unit = unit.Length > 20 ? unit[..20] : unit, SellPrice = req.SellPrice,
            Category = string.IsNullOrWhiteSpace(req.Category) ? null : req.Category.Trim()[..Math.Min(100, req.Category.Trim().Length)],
        };
        await using var tx = await db.Database.BeginTransactionAsync();
        db.Products.Add(p);
        await db.SaveChangesAsync();
        if (req.InitialQty > 0)
        {
            var loc = req.LocationId is int lid && await db.StockLocations.AnyAsync(l => l.Id == lid && l.IsActive) ? lid : await stock.DefaultLocationIdAsync();
            await stock.ApplyAsync(p.Id, loc, MovementType.Giris, req.InitialQty.Value, UserId, "Açılış stoğu (barkodla kayıt)");
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();
        return Json(new { id = p.Id });
    }

    /// <summary>Stok hareketi; jobId verilirse malzeme iş emrine eklenir (stoktan düşerek).</summary>
    [HttpPost("api/hareket")]
    public async Task<IActionResult> Move([FromBody] MoveApiRequest req)
    {
        // Eksi stoğa yalnızca yönetici/ofis izin verebilir; teknisyen önce giriş yapmalı ya da ofise bildirmeli.
        var force = req.Force && IsOffice;
        try
        {
            if (req.Qty <= 0 && req.Type != "sayim") return BadRequest(new { error = "Miktar sıfırdan büyük olmalı." });
            if (req.Qty > 1_000_000) return BadRequest(new { error = "Miktar çok büyük." });
            if (!await db.StockLocations.AnyAsync(l => l.Id == req.LocationId && l.IsActive)) return BadRequest(new { error = "Stok yeri bulunamadı." });
            if (req.JobId is int jid)
            {
                if (await MyJobAsync(jid) is null) return NotFound(new { error = "İş bulunamadı." });
                await jobs.AddMaterialAsync(jid, req.ProductId, req.LocationId, null, req.Qty, null, null, UserId, force);
            }
            else if (req.Type == "aktar")
            {
                if (req.ToLocationId is not int to || !await db.StockLocations.AnyAsync(l => l.Id == to && l.IsActive)) return BadRequest(new { error = "Hedef stok yerini seçin." });
                await using var tx = await db.Database.BeginTransactionAsync();
                await stock.TransferAsync(req.ProductId, req.LocationId, to, req.Qty, UserId, req.Note?.Trim(), force);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
            else
            {
                var type = req.Type switch { "giris" => MovementType.Giris, "cikis" => MovementType.Cikis, "sayim" => MovementType.Sayim, _ => (MovementType?)null };
                if (type is null) return BadRequest(new { error = "Geçersiz işlem." });
                if (type == MovementType.Sayim && !IsOffice && !await db.StockLocations.AnyAsync(l => l.Id == req.LocationId && l.AssignedUserId == UserId))
                    return StatusCode(403, new { error = "Sayımı yalnızca kendi aracınızda yapabilirsiniz." });
                await using var tx = await db.Database.BeginTransactionAsync();
                await stock.ApplyAsync(req.ProductId, req.LocationId, type.Value, req.Qty, UserId, req.Note?.Trim(), force: force);
                await db.SaveChangesAsync();
                await tx.CommitAsync();
            }
        }
        catch (StockException ex) when (ex.NeedsForce && IsOffice) { return Conflict(new { error = ex.Message, needsForce = true }); }
        catch (StockException ex) when (ex.NeedsForce) { return BadRequest(new { error = ex.Message + " Stokta yeterli yok: önce giriş yapın ya da ofise bildirin." }); }
        catch (StockException ex) { return BadRequest(new { error = ex.Message }); }
        catch (JobException ex) { return BadRequest(new { error = ex.Message }); }
        catch (DbUpdateConcurrencyException) { return Conflict(new { error = "Stok aynı anda değişti, tekrar deneyin." }); }

        var p = await db.Products.Include(x => x.Levels).ThenInclude(l => l.Location).FirstAsync(x => x.Id == req.ProductId);
        return Json(await ProductDtoAsync(p, req.LocationId));
    }

    /* ---------- Stok görüntüleme ---------- */
    [HttpGet("stok")]
    public async Task<IActionResult> Stock(string? q, int? konum)
    {
        var locs = await LocationsAsync();
        var loc = konum is int k && locs.Any(l => l.Id == k) ? k : await CurrentLocationAsync(locs);
        var query = db.Products.Include(p => p.Levels).Where(p => p.IsActive);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var like = $"%{q.Trim()}%";
            query = query.Where(p => p.Barcode == q.Trim() || EF.Functions.ILike(p.Name, like) || (p.Brand != null && EF.Functions.ILike(p.Brand, like)));
        }
        else query = query.Where(p => p.Levels.Any(l => l.LocationId == loc && l.Qty != 0));
        ViewData["Locations"] = locs;
        ViewData["LocationId"] = loc;
        ViewData["Q"] = q;
        ViewData["Title"] = "Stok";
        return View(await query.OrderBy(p => p.Name).Take(200).ToListAsync());
    }

    /* ---------- İşlerim ---------- */
    [HttpGet("isler")]
    public async Task<IActionResult> Jobs()
    {
        var since = Tr.DayStartUtc(Tr.Today.AddDays(-1));
        ViewData["Title"] = "İşlerim";
        return View(await db.Jobs.Include(j => j.Customer)
            .Where(j => j.TechnicianId == UserId && j.Status != JobStatus.Iptal && (j.Status != JobStatus.Tamamlandi || j.CompletedAt >= since))
            .OrderBy(j => j.Status == JobStatus.Tamamlandi).ThenBy(j => j.ScheduledStart ?? DateTime.MaxValue).Take(60).ToListAsync());
    }

    [HttpGet("is/{id:int}")]
    public async Task<IActionResult> Job(int id)
    {
        var job = await MyJobAsync(id, full: true);
        if (job is null) return NotFound();
        ViewData["Title"] = job.Title;
        return View(job);
    }

    [HttpPost("is/{id:int}/durum")]
    public async Task<IActionResult> JobStatusPost(int id, JobStatus status)
    {
        var job = await MyJobAsync(id);
        if (job is null) return NotFound();
        if (status is not (JobStatus.Yolda or JobStatus.Sahada or JobStatus.Tamamlandi or JobStatus.Planlandi)) return BadRequest();
        try { await jobs.SetStatusAsync(job, status); TempData["Success"] = $"Durum: {Tr.Label(status)}"; }
        catch (JobException ex) { TempData["Error"] = ex.Message; }
        return Redirect($"/depo/is/{id}");
    }

    [HttpPost("is/{id:int}/kontrol/{itemId:int}")]
    public async Task<IActionResult> Toggle(int id, int itemId, bool done)
    {
        if (await MyJobAsync(id) is null) return NotFound();
        try { await jobs.ToggleChecklistAsync(id, itemId, done); } catch (JobException ex) { TempData["Error"] = ex.Message; }
        return Redirect($"/depo/is/{id}#kontrol");
    }

    [HttpPost("is/{id:int}/foto"), RequestSizeLimit(60_000_000)]
    public async Task<IActionResult> Photos(int id, List<IFormFile> files, PhotoKind kind)
    {
        if (await MyJobAsync(id) is null) return NotFound();
        var n = await jobs.AddPhotosAsync(id, files, kind, null);
        if (n == 0) TempData["Error"] = "Fotoğraf yüklenemedi."; else TempData["Success"] = $"{n} fotoğraf eklendi.";
        return Redirect($"/depo/is/{id}#foto");
    }

    [HttpPost("is/{id:int}/olcum")]
    public async Task<IActionResult> Measurement(int id, MeasurementType type, decimal value, string? point)
    {
        if (await MyJobAsync(id) is null) return NotFound();
        try
        {
            var m = await jobs.AddMeasurementAsync(id, type, value, point, null, null, UserId);
            if (m.IsOk) TempData["Success"] = "Ölçüm kaydedildi — uygun.";
            else TempData["Error"] = $"Ölçüm sınır dışı! ({MeasurementRules.Limit(type)})";
        }
        catch (JobException ex) { TempData["Error"] = ex.Message; }
        return Redirect($"/depo/is/{id}#olcum");
    }

    [HttpPost("is/{id:int}/imza")]
    public async Task<IActionResult> Sign(int id, string? dataUrl, string? signedBy)
    {
        if (await MyJobAsync(id) is null) return NotFound();
        try { await jobs.SaveSignatureAsync(id, dataUrl, signedBy); TempData["Success"] = "İmza kaydedildi."; }
        catch (JobException ex) { TempData["Error"] = ex.Message; }
        return Redirect($"/depo/is/{id}#imza");
    }

    [HttpPost("is/{id:int}/malzeme/{mid:int}/sil")]
    public async Task<IActionResult> RemoveMaterial(int id, int mid)
    {
        if (await MyJobAsync(id) is null) return NotFound();
        try { await jobs.RemoveMaterialAsync(id, mid, UserId); TempData["Success"] = "Malzeme kaldırıldı, stok iade edildi."; }
        catch (Exception ex) when (ex is JobException or StockException) { TempData["Error"] = ex.Message; }
        return Redirect($"/depo/is/{id}#malzeme");
    }

    /// <summary>Canlı saha haritası için son konum.</summary>
    [HttpPost("api/konum")]
    public async Task<IActionResult> Position([FromBody] PositionRequest req)
    {
        if (req.Lat is < -90 or > 90 || req.Lng is < -180 or > 180) return BadRequest();
        var me = await db.Users.FindAsync(UserId);
        if (me is null) return Unauthorized();
        me.LastLat = Math.Round(req.Lat, 6);
        me.LastLng = Math.Round(req.Lng, 6);
        me.LastSeenAt = DateTime.UtcNow;
        await db.SaveChangesAsync();
        return Ok(new { ok = true });
    }

    [HttpGet("sifre")]
    public IActionResult Password() { ViewData["Title"] = "Şifre"; return View(); }

    [HttpPost("sifre")]
    public async Task<IActionResult> Password(string currentPassword, string newPassword)
    {
        var u = await users.GetUserAsync(User);
        if (u is null) return Challenge();
        var r = await users.ChangePasswordAsync(u, currentPassword ?? "", newPassword ?? "");
        if (!r.Succeeded) { TempData["Error"] = string.Join(" ", r.Errors.Select(e => e.Description)); return Redirect("/depo/sifre"); }
        await signIn.RefreshSignInAsync(u);
        TempData["Success"] = "Şifreniz değiştirildi.";
        return Redirect("/depo");
    }
}
