using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Areas.Panel.Controllers;

[Route("panel/uyum")]
public class ComplianceController(AppDbContext db, FileStorage files) : PanelController
{
    /// <summary>Ölçüm arşivi: topraklama, izolasyon, RCD, paratoner.</summary>
    [HttpGet("")]
    public async Task<IActionResult> Index(MeasurementType? tur, bool uygunsuz = false, bool yaklasan = false, int? musteri = null)
    {
        var q = db.Measurements.Include(m => m.Customer).Include(m => m.Job).Include(m => m.MeasuredBy).AsQueryable();
        if (tur != null) q = q.Where(m => m.Type == tur);
        if (musteri != null) q = q.Where(m => m.CustomerId == musteri);
        var today = Tr.Today;
        if (yaklasan) { var soon = today.AddDays(30); q = q.Where(m => m.NextDue != null && m.NextDue <= soon); }
        var list = await q.OrderByDescending(m => m.MeasuredAt).ThenByDescending(m => m.Id).Take(500).ToListAsync();
        if (uygunsuz) list = list.Where(m => !m.IsOk).ToList();

        var all = await db.Measurements.Select(m => new { m.Type, m.Value, m.NextDue }).ToListAsync();
        ViewData["Stats"] = (all.Count, all.Count(m => !MeasurementRules.IsOk(m.Type, m.Value)), all.Count(m => m.NextDue != null && m.NextDue <= today.AddDays(30)));
        ViewData["Customers"] = await db.Customers.OrderBy(c => c.Name).Select(c => new Customer { Id = c.Id, Name = c.Name }).ToListAsync();
        ViewData["F"] = (tur, uygunsuz, yaklasan, musteri);
        ViewData["Title"] = "Güvenlik & Uyum";
        return View(list);
    }

    [HttpPost("olcum")]
    public async Task<IActionResult> AddMeasurement(int? customerId, MeasurementType type, decimal value, string? point, DateOnly? measuredAt, DateOnly? nextDue, string? note)
    {
        if (value < 0) { Error("Değer negatif olamaz."); return Redirect("/panel/uyum"); }
        var m = new Measurement
        {
            CustomerId = customerId, Type = type, Value = value, Point = point?.Trim(), MeasuredAt = measuredAt ?? Tr.Today,
            NextDue = nextDue ?? (measuredAt ?? Tr.Today).AddYears(1), Note = note?.Trim(), MeasuredById = UserId,
        };
        db.Measurements.Add(m);
        await db.SaveChangesAsync();
        if (m.IsOk) Success("Ölçüm kaydedildi."); else Error($"Ölçüm kaydedildi — SINIR DIŞI ({MeasurementRules.Limit(type)}).");
        return Redirect("/panel/uyum");
    }

    [HttpPost("olcum/{id:int}/sil")]
    public async Task<IActionResult> DeleteMeasurement(int id)
    {
        var m = await db.Measurements.FindAsync(id);
        if (m != null) { db.Measurements.Remove(m); await db.SaveChangesAsync(); }
        return BackTo("/panel/uyum");
    }

    /// <summary>Personel belgeleri ve bitiş tarihleri.</summary>
    [HttpGet("belgeler")]
    public async Task<IActionResult> Documents()
    {
        ViewData["Users"] = await db.Users.Where(u => u.IsActive).OrderBy(u => u.FullName).ToListAsync();
        ViewData["Title"] = "Personel belgeleri";
        return View(await db.StaffDocuments.Include(d => d.User).OrderBy(d => d.ExpiresAt == null).ThenBy(d => d.ExpiresAt).ToListAsync());
    }

    [HttpPost("belgeler"), RequestSizeLimit(12_000_000)]
    public async Task<IActionResult> AddDocument(string userId, string name, string? documentNo, DateOnly? issuedAt, DateOnly? expiresAt, IFormFile? file)
    {
        if (string.IsNullOrWhiteSpace(name) || !await db.Users.AnyAsync(u => u.Id == userId)) { Error("Personel ve belge adı gerekli."); return Redirect("/panel/uyum/belgeler"); }
        string? path = null;
        if (file is { Length: > 0 })
        {
            path = await files.SaveDocumentAsync(file, $"{FileStorage.PrivateFolder}/belgeler");
            if (path is null) { Error("Dosya yüklenemedi (PDF veya görsel, en fazla 10 MB)."); return Redirect("/panel/uyum/belgeler"); }
        }
        db.StaffDocuments.Add(new StaffDocument { UserId = userId, Name = name.Trim(), DocumentNo = documentNo?.Trim(), IssuedAt = issuedAt, ExpiresAt = expiresAt, FilePath = path });
        await db.SaveChangesAsync();
        Success("Belge eklendi.");
        return Redirect("/panel/uyum/belgeler");
    }

    [HttpPost("belgeler/{id:int}/sil")]
    public async Task<IActionResult> DeleteDocument(int id)
    {
        var d = await db.StaffDocuments.FindAsync(id);
        if (d != null) { files.Delete(d.FilePath); db.StaffDocuments.Remove(d); await db.SaveChangesAsync(); }
        return Redirect("/panel/uyum/belgeler");
    }
}
