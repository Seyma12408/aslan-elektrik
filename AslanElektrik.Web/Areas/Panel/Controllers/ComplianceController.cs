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
    public async Task<IActionResult> AddMeasurement(int? id, int? customerId, MeasurementType type, decimal value, string? point, DateOnly? measuredAt, DateOnly? nextDue, string? note)
    {
        if (value < 0) { Error("Değer negatif olamaz."); return BackTo("/panel/uyum"); }
        Measurement? m;
        if (id is int mid) { m = await db.Measurements.FindAsync(mid); if (m is null) return NotFound(); }
        else { m = new Measurement { MeasuredById = UserId }; db.Measurements.Add(m); }
        if (customerId != null && !await db.Customers.AnyAsync(c => c.Id == customerId)) customerId = null;
        m.CustomerId = customerId; m.Type = type; m.Value = value; m.Point = point?.Trim();
        m.MeasuredAt = measuredAt ?? Tr.Today;
        m.NextDue = nextDue ?? m.MeasuredAt.AddYears(1);
        m.Note = note?.Trim();
        await db.SaveChangesAsync();
        if (m.IsOk) Success(id is null ? "Ölçüm kaydedildi." : "Ölçüm güncellendi."); else Error($"Ölçüm kaydedildi — SINIR DIŞI ({MeasurementRules.Limit(type)}).");
        return BackTo("/panel/uyum");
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
    public async Task<IActionResult> AddDocument(int? id, string userId, string name, string? documentNo, DateOnly? issuedAt, DateOnly? expiresAt, IFormFile? file)
    {
        if (string.IsNullOrWhiteSpace(name) || !await db.Users.AnyAsync(u => u.Id == userId)) { Error("Personel ve belge adı gerekli."); return Redirect("/panel/uyum/belgeler"); }
        string? path = null;
        if (file is { Length: > 0 })
        {
            path = await files.SaveDocumentAsync(file, $"{FileStorage.PrivateFolder}/belgeler");
            if (path is null) { Error("Dosya yüklenemedi (PDF veya görsel, en fazla 10 MB)."); return Redirect("/panel/uyum/belgeler"); }
        }
        StaffDocument? d;
        if (id is int did) { d = await db.StaffDocuments.FindAsync(did); if (d is null) return NotFound(); }
        else { d = new StaffDocument(); db.StaffDocuments.Add(d); }
        d.UserId = userId; d.Name = name.Trim(); d.DocumentNo = documentNo?.Trim(); d.IssuedAt = issuedAt; d.ExpiresAt = expiresAt;
        if (path != null) { files.Delete(d.FilePath); d.FilePath = path; }
        await db.SaveChangesAsync();
        Success(id is null ? "Belge eklendi." : "Belge güncellendi.");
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
