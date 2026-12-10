using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Areas.Panel.Controllers;

[Route("panel/site")]
public class ContentController(AppDbContext db, FileStorage files, SiteSettings settings) : PanelController
{
    public static readonly string[] Icons =
    [
        "icon-socket", "icon-settings", "icon-ceiling-lamp", "icon-ceiling-lamp-2", "icon-lamp", "icon-smart-lighting", "icon-chirger",
        "icon-certified", "icon-technician-1", "icon-services", "icon-setting", "fas fa-th-large", "fas fa-shield-alt", "fas fa-video",
        "fas fa-bolt", "fas fa-solar-panel", "fas fa-plug", "fas fa-tools", "fas fa-industry", "fas fa-home", "fas fa-bell", "fas fa-wifi",
    ];

    /* ---------- Hizmetler ---------- */
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        ViewData["Title"] = "Web sitesi";
        return View(await db.SiteServices.OrderBy(s => s.Sort).ThenBy(s => s.Id).ToListAsync());
    }

    [HttpGet("hizmet/yeni")]
    public IActionResult NewService() { ViewData["Title"] = "Yeni hizmet"; return View("Service", new SiteService { Sort = 100 }); }

    [HttpGet("hizmet/{id:int}")]
    public async Task<IActionResult> Service(int id)
    {
        var s = await db.SiteServices.FindAsync(id);
        if (s is null) return NotFound();
        ViewData["Title"] = s.Title;
        return View(s);
    }

    [HttpPost("hizmet/{id:int?}"), RequestSizeLimit(12_000_000)]
    public async Task<IActionResult> SaveService(int? id, IFormFile? image, bool removeImage = false)
    {
        var s = id is int sid ? await db.SiteServices.FindAsync(sid) : new SiteService();
        if (s is null) return NotFound();
        await TryUpdateModelAsync(s, "", x => x.Title, x => x.Icon, x => x.Summary, x => x.Body, x => x.Sort, x => x.IsActive, x => x.Slug);
        s.Title = s.Title?.Trim() ?? "";
        if (s.Title.Length == 0) { ModelState.AddModelError("Title", "Başlık gerekli."); ViewData["Title"] = "Hizmet"; return View("Service", s); }
        var slug = Tr.Slugify(string.IsNullOrWhiteSpace(s.Slug) ? s.Title : s.Slug);
        var baseSlug = slug; var n = 2;
        while (await db.SiteServices.AnyAsync(x => x.Slug == slug && x.Id != s.Id)) slug = $"{baseSlug}-{n++}";
        s.Slug = slug;
        if (!Icons.Contains(s.Icon)) s.Icon = "icon-socket";
        if (removeImage) { files.Delete(s.ImagePath); s.ImagePath = null; }
        if (image is { Length: > 0 })
        {
            var url = await files.SaveImageAsync(image, "hizmetler");
            if (url is null) Error("Görsel yüklenemedi (JPG, PNG, WEBP; en fazla 10 MB).");
            else { files.Delete(s.ImagePath); s.ImagePath = url; }
        }
        if (s.Id == 0) db.SiteServices.Add(s);
        await db.SaveChangesAsync();
        Success("Hizmet kaydedildi.");
        return Redirect("/panel/site");
    }

    [HttpPost("hizmet/{id:int}/sil")]
    public async Task<IActionResult> DeleteService(int id)
    {
        var s = await db.SiteServices.FindAsync(id);
        if (s != null) { files.Delete(s.ImagePath); db.SiteServices.Remove(s); await db.SaveChangesAsync(); Success("Hizmet silindi."); }
        return Redirect("/panel/site");
    }

    /* ---------- Projeler (referans galerisi) ---------- */
    [HttpGet("projeler")]
    public async Task<IActionResult> Projects()
    {
        ViewData["Title"] = "Projeler";
        return View(await db.SiteProjects.OrderBy(p => p.Sort).ThenByDescending(p => p.Id).ToListAsync());
    }

    [HttpGet("proje/yeni")]
    public IActionResult NewProject() { ViewData["Title"] = "Yeni proje"; return View("Project", new SiteProject()); }

    [HttpGet("proje/{id:int}")]
    public async Task<IActionResult> Project(int id)
    {
        var p = await db.SiteProjects.FindAsync(id);
        if (p is null) return NotFound();
        ViewData["Title"] = p.Title;
        return View(p);
    }

    [HttpPost("proje/{id:int?}"), RequestSizeLimit(12_000_000)]
    public async Task<IActionResult> SaveProject(int? id, IFormFile? image)
    {
        var p = id is int pid ? await db.SiteProjects.FindAsync(pid) : new SiteProject();
        if (p is null) return NotFound();
        await TryUpdateModelAsync(p, "", x => x.Title, x => x.Location, x => x.Summary, x => x.Category, x => x.DoneAt, x => x.Sort, x => x.IsActive);
        p.Title = p.Title?.Trim() ?? "";
        if (p.Title.Length == 0) { ModelState.AddModelError("Title", "Başlık gerekli."); ViewData["Title"] = "Proje"; return View("Project", p); }
        if (image is { Length: > 0 })
        {
            var url = await files.SaveImageAsync(image, "projeler");
            if (url is null) Error("Görsel yüklenemedi.");
            else { files.Delete(p.ImagePath); p.ImagePath = url; }
        }
        if (p.Id == 0) db.SiteProjects.Add(p);
        await db.SaveChangesAsync();
        Success("Proje kaydedildi.");
        return Redirect("/panel/site/projeler");
    }

    [HttpPost("proje/{id:int}/sil")]
    public async Task<IActionResult> DeleteProject(int id)
    {
        var p = await db.SiteProjects.FindAsync(id);
        if (p != null) { files.Delete(p.ImagePath); db.SiteProjects.Remove(p); await db.SaveChangesAsync(); Success("Proje silindi."); }
        return Redirect("/panel/site/projeler");
    }

    /* ---------- Müşteri yorumları ---------- */
    [HttpGet("yorumlar")]
    public async Task<IActionResult> Testimonials()
    {
        ViewData["Title"] = "Müşteri yorumları";
        return View(await db.Testimonials.OrderBy(t => t.Sort).ThenByDescending(t => t.Id).ToListAsync());
    }

    [HttpPost("yorumlar")]
    public async Task<IActionResult> SaveTestimonial(int? id)
    {
        var t = id is int tid ? await db.Testimonials.FindAsync(tid) : new Testimonial();
        if (t is null) return NotFound();
        await TryUpdateModelAsync(t, "", x => x.Name, x => x.Location, x => x.Text, x => x.Rating, x => x.Sort, x => x.IsActive);
        if (string.IsNullOrWhiteSpace(t.Name) || string.IsNullOrWhiteSpace(t.Text)) { Error("Ad ve yorum gerekli."); return Redirect("/panel/site/yorumlar"); }
        t.Rating = Math.Clamp(t.Rating, 1, 5);
        if (t.Id == 0) db.Testimonials.Add(t);
        await db.SaveChangesAsync();
        Success("Yorum kaydedildi.");
        return Redirect("/panel/site/yorumlar");
    }

    [HttpPost("yorumlar/{id:int}/sil")]
    public async Task<IActionResult> DeleteTestimonial(int id)
    {
        var t = await db.Testimonials.FindAsync(id);
        if (t != null) { db.Testimonials.Remove(t); await db.SaveChangesAsync(); }
        return Redirect("/panel/site/yorumlar");
    }

    /* ---------- Ayarlar (yalnızca yönetici) ---------- */
    private static readonly string[] ImageKeys = ["about_image_1", "about_image_2", "why_image"];

    [HttpGet("ayarlar"), Authorize(Roles = Roles.Yonetici)]
    public async Task<IActionResult> Settings()
    {
        ViewData["Title"] = "Ayarlar";
        return View(await settings.AllAsync());
    }

    [HttpPost("ayarlar"), Authorize(Roles = Roles.Yonetici), RequestSizeLimit(40_000_000)]
    public async Task<IActionResult> SaveSettings(IFormCollection form)
    {
        var current = await settings.AllAsync();
        var values = new Dictionary<string, string?>();
        foreach (var key in SiteSettings.Defaults.Keys)
        {
            if (ImageKeys.Contains(key))
            {
                if (form.Files.GetFile(key) is { Length: > 0 } file)
                {
                    var url = await files.SaveImageAsync(file, "site");
                    if (url is null) Error("Bir görsel yüklenemedi (JPG, PNG, WEBP; en fazla 10 MB).");
                    else { files.Delete(current.Get(key)); values[key] = url; }
                }
                else if (form[$"remove_{key}"] == "true") { files.Delete(current.Get(key)); values[key] = ""; }
                continue;
            }
            if (key == "intro_enabled") { values[key] = form[key] == "1" ? "1" : "0"; continue; }
            if (form.ContainsKey(key)) values[key] = form[key].ToString().Trim();
        }
        await settings.SaveAsync(values);
        if (TempData["Error"] is null) Success("Ayarlar kaydedildi.");
        return Redirect("/panel/site/ayarlar");
    }
}
