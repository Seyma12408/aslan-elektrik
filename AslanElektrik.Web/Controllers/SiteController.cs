using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using System.Text;

namespace AslanElektrik.Web.Controllers;

public class ContactForm
{
    public string? Name { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Service { get; set; }
    public string? Message { get; set; }
    public bool Urgent { get; set; }
    public string? Website { get; set; } // bot tuzağı
    public string? ReturnTo { get; set; }
}

public class SiteController(AppDbContext db, SiteSettings settings, Mailer mailer) : Controller
{
    private Task<List<SiteService>> ActiveServices() =>
        db.SiteServices.AsNoTracking().Where(s => s.IsActive).OrderBy(s => s.Sort).ThenBy(s => s.Id).ToListAsync();

    [HttpGet("/")]
    public async Task<IActionResult> Index()
    {
        ViewBag.Services = await ActiveServices();
        ViewBag.Projects = await db.SiteProjects.AsNoTracking().Where(p => p.IsActive)
            .OrderBy(p => p.Sort).ThenByDescending(p => p.DoneAt).Take(9).ToListAsync();
        ViewBag.Testimonials = await db.Testimonials.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.Sort).ToListAsync();
        return View();
    }

    [HttpGet("/hizmetler")]
    public async Task<IActionResult> Services()
    {
        ViewBag.Services = await ActiveServices();
        return View();
    }

    [HttpGet("/hizmetler/{slug}")]
    public async Task<IActionResult> Service(string slug)
    {
        var service = await db.SiteServices.AsNoTracking().FirstOrDefaultAsync(s => s.Slug == slug && s.IsActive);
        if (service is null) return NotFound();
        ViewBag.Services = await ActiveServices();
        return View(service);
    }

    [HttpGet("/projeler")]
    public async Task<IActionResult> Projects()
    {
        ViewBag.Projects = await db.SiteProjects.AsNoTracking().Where(p => p.IsActive)
            .OrderBy(p => p.Sort).ThenByDescending(p => p.DoneAt).ToListAsync();
        return View();
    }

    [HttpGet("/hakkimizda")]
    public async Task<IActionResult> About()
    {
        ViewBag.Services = await ActiveServices();
        ViewBag.Testimonials = await db.Testimonials.AsNoTracking().Where(t => t.IsActive).OrderBy(t => t.Sort).ToListAsync();
        return View();
    }

    [HttpGet("/iletisim")]
    public async Task<IActionResult> Contact(string? hizmet)
    {
        ViewBag.Services = await ActiveServices();
        ViewBag.Selected = hizmet;
        return View();
    }

    [HttpPost("/iletisim"), EnableRateLimiting("contact")]
    public async Task<IActionResult> Contact(ContactForm form)
    {
        var back = form.ReturnTo == "home" ? "/#iletisim" : "/iletisim";
        if (!string.IsNullOrEmpty(form.Website)) return Redirect(back);

        var name = form.Name?.Trim() ?? "";
        var phone = form.Phone?.Trim() ?? "";
        if (name.Length < 2 || phone.Count(char.IsDigit) < 10)
        {
            TempData["Error"] = "Lütfen adınızı ve geçerli bir telefon numarası girin.";
            return Redirect(back);
        }
        var req = new ContactRequest
        {
            Name = Cut(name, 100)!,
            Phone = Cut(phone, 30)!,
            Email = Cut(form.Email, 120),
            ServiceName = Cut(form.Service, 150),
            Message = Cut(form.Message, 3000),
            IsUrgent = form.Urgent,
            Ip = HttpContext.Connection.RemoteIpAddress?.ToString(),
        };
        db.ContactRequests.Add(req);
        await db.SaveChangesAsync();

        // info@ adresine bildirim (arka planda; mail gitmese de talep panelde durur)
        var s = await settings.AllAsync();
        var body = new StringBuilder()
            .AppendLine("Web sitesindeki iletişim formundan yeni talep geldi.")
            .AppendLine()
            .AppendLine($"Ad Soyad : {req.Name}")
            .AppendLine($"Telefon  : {req.Phone}")
            .AppendLine($"E-posta  : {req.Email ?? "-"}")
            .AppendLine($"Hizmet   : {req.ServiceName ?? "-"}")
            .AppendLine($"Acil     : {(req.IsUrgent ? "EVET" : "Hayır")}")
            .AppendLine()
            .AppendLine("Mesaj:")
            .AppendLine(req.Message ?? "-")
            .AppendLine()
            .AppendLine($"Panelde görmek için: {Request.Scheme}://{Request.Host}/panel")
            .ToString();
        mailer.Enqueue(new OutgoingMail(
            To: s.Get("notify_email"),
            Subject: $"{(req.IsUrgent ? "[ACİL] " : "")}Yeni talep: {req.Name} - {req.Phone}",
            Body: body,
            ReplyTo: req.Email));
        TempData["Success"] = "Talebiniz bize ulaştı. En kısa sürede sizi arayacağız.";
        return Redirect(back);
    }

    private static string? Cut(string? s, int max) => string.IsNullOrWhiteSpace(s) ? null : s.Trim().Length > max ? s.Trim()[..max] : s.Trim();

    [HttpGet("/robots.txt")]
    public IActionResult Robots()
    {
        var host = $"{Request.Scheme}://{Request.Host}";
        return Content($"User-agent: *\nDisallow: /panel\nDisallow: /depo\nSitemap: {host}/sitemap.xml\n", "text/plain");
    }

    [HttpGet("/sitemap.xml")]
    public async Task<IActionResult> Sitemap()
    {
        var host = $"{Request.Scheme}://{Request.Host}";
        var urls = new List<string> { "/", "/hizmetler", "/projeler", "/hakkimizda", "/iletisim" };
        urls.AddRange((await ActiveServices()).Select(s => "/hizmetler/" + s.Slug));
        var sb = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<urlset xmlns=\"http://www.sitemaps.org/schemas/sitemap/0.9\">\n");
        foreach (var u in urls) sb.Append($"  <url><loc>{host}{u}</loc></url>\n");
        sb.Append("</urlset>\n");
        return Content(sb.ToString(), "application/xml");
    }

    [Route("/hata/{code:int?}")]
    public IActionResult Error(int? code)
    {
        Response.StatusCode = code ?? 500;
        ViewBag.Code = code ?? 500;
        return View("Error");
    }
}
