using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Services;

public class JobException(string message) : Exception(message);

/// <summary>İş emri işlemleri: panel ve saha (teknisyen) uygulaması aynı kuralları kullanır.</summary>
public class JobService(AppDbContext db, StockService stock, Numbering numbering, FileStorage files)
{
    public IQueryable<Job> Full() => db.Jobs
        .Include(j => j.Customer).Include(j => j.Technician)
        .Include(j => j.Checklist.OrderBy(c => c.Sort))
        .Include(j => j.Materials).ThenInclude(m => m.Product)
        .Include(j => j.Photos.OrderBy(p => p.CreatedAt))
        .Include(j => j.Measurements.OrderBy(m => m.Id)).ThenInclude(m => m.MeasuredBy)
        .AsSplitQuery();

    /// <summary>Yeni iş: numara verir, standart güvenlik kontrol listesini ekler.</summary>
    public async Task<Job> CreateAsync(Job job)
    {
        job.No = await numbering.NextJobNoAsync();
        job.CreatedAt = DateTime.UtcNow;
        if (job.Status == JobStatus.Bekliyor && job.TechnicianId != null && job.ScheduledStart != null)
            job.Status = JobStatus.Planlandi;
        var i = 0;
        foreach (var (text, safety) in Seed.DefaultChecklist)
            job.Checklist.Add(new JobChecklistItem { Text = text, IsSafety = safety, Sort = i++ });
        db.Jobs.Add(job);
        await db.SaveChangesAsync();
        return job;
    }

    /// <summary>Durum değişikliği. Tamamlamak için güvenlik adımları işaretlenmiş olmalı.</summary>
    public async Task SetStatusAsync(Job job, JobStatus status)
    {
        if (status == JobStatus.Tamamlandi)
        {
            var missing = await db.JobChecklistItems.Where(c => c.JobId == job.Id && c.IsSafety && !c.Done).Select(c => c.Text).ToListAsync();
            if (missing.Count > 0)
                throw new JobException("Güvenlik adımları tamamlanmadan iş kapatılamaz: " + string.Join("; ", missing));
            job.CompletedAt ??= DateTime.UtcNow;
        }
        else if (status != JobStatus.Iptal) job.CompletedAt = null;

        if (status is JobStatus.Yolda or JobStatus.Sahada) job.StartedAt ??= DateTime.UtcNow;
        job.Status = status;
        await db.SaveChangesAsync();
    }

    public async Task ToggleChecklistAsync(int jobId, int itemId, bool done)
    {
        var item = await db.JobChecklistItems.FirstOrDefaultAsync(c => c.Id == itemId && c.JobId == jobId) ?? throw new JobException("Madde bulunamadı.");
        item.Done = done;
        item.DoneAt = done ? DateTime.UtcNow : null;
        await db.SaveChangesAsync();
    }

    public async Task AddChecklistAsync(int jobId, string text, bool safety)
    {
        text = text.Trim();
        if (text.Length == 0) return;
        var sort = await db.JobChecklistItems.Where(c => c.JobId == jobId).Select(c => (int?)c.Sort).MaxAsync() ?? 0;
        db.JobChecklistItems.Add(new JobChecklistItem { JobId = jobId, Text = text.Length > 200 ? text[..200] : text, IsSafety = safety, Sort = sort + 1 });
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Malzeme ekler. Ürün seçildiyse ilgili konumdan stok düşülür (aynı işlemde).
    /// </summary>
    public async Task<JobMaterial> AddMaterialAsync(int jobId, int? productId, int? locationId, string? name, decimal qty,
        string? unit, decimal? unitPrice, string? userId, bool force = false)
    {
        if (qty <= 0) throw new JobException("Miktar sıfırdan büyük olmalı.");
        var job = await db.Jobs.FindAsync(jobId) ?? throw new JobException("İş bulunamadı.");
        var m = new JobMaterial { JobId = jobId, Qty = qty };

        await using var tx = await db.Database.BeginTransactionAsync();
        if (productId is int pid)
        {
            var p = await db.Products.FindAsync(pid) ?? throw new JobException("Ürün bulunamadı.");
            var loc = locationId ?? await stock.DefaultLocationIdAsync();
            await stock.ApplyAsync(pid, loc, MovementType.Cikis, qty, userId, $"İş {job.No}", jobId, force);
            m.ProductId = pid;
            m.LocationId = loc;
            m.Name = p.Name;
            m.Unit = p.Unit;
            m.UnitPrice = unitPrice ?? p.SellPrice ?? 0;
            m.UnitCost = p.BuyPrice ?? 0;
        }
        else
        {
            if (string.IsNullOrWhiteSpace(name)) throw new JobException("Malzeme adı girin.");
            m.Name = name.Trim();
            m.Unit = string.IsNullOrWhiteSpace(unit) ? "adet" : unit.Trim();
            m.UnitPrice = unitPrice ?? 0;
        }
        db.JobMaterials.Add(m);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
        return m;
    }

    /// <summary>Malzemeyi kaldırır; stoktan düşülmüşse aynı konuma iade girişi yapılır.</summary>
    public async Task RemoveMaterialAsync(int jobId, int materialId, string? userId)
    {
        var m = await db.JobMaterials.Include(x => x.Job).FirstOrDefaultAsync(x => x.Id == materialId && x.JobId == jobId)
            ?? throw new JobException("Malzeme bulunamadı.");
        await using var tx = await db.Database.BeginTransactionAsync();
        if (m.ProductId is int pid && m.LocationId is int loc)
            await stock.ApplyAsync(pid, loc, MovementType.Giris, m.Qty, userId, $"İş {m.Job!.No} iade", jobId);
        db.JobMaterials.Remove(m);
        await db.SaveChangesAsync();
        await tx.CommitAsync();
    }

    public async Task<int> AddPhotosAsync(int jobId, IEnumerable<IFormFile> uploads, PhotoKind kind, string? caption)
    {
        var n = 0;
        foreach (var f in uploads)
        {
            var url = await files.SaveImageAsync(f, $"{FileStorage.PrivateFolder}/isler/{jobId}");
            if (url is null) continue;
            db.JobPhotos.Add(new JobPhoto { JobId = jobId, Path = url, Kind = kind, Caption = caption?.Trim() });
            n++;
        }
        await db.SaveChangesAsync();
        return n;
    }

    public async Task DeletePhotoAsync(int jobId, int photoId)
    {
        var p = await db.JobPhotos.FirstOrDefaultAsync(x => x.Id == photoId && x.JobId == jobId);
        if (p is null) return;
        files.Delete(p.Path);
        db.JobPhotos.Remove(p);
        await db.SaveChangesAsync();
    }

    public async Task<Measurement> AddMeasurementAsync(int jobId, MeasurementType type, decimal value, string? point, DateOnly? nextDue, string? note, string? userId)
    {
        var job = await db.Jobs.FindAsync(jobId) ?? throw new JobException("İş bulunamadı.");
        if (value < 0) throw new JobException("Ölçüm değeri negatif olamaz.");
        var m = new Measurement
        {
            JobId = jobId,
            CustomerId = job.CustomerId,
            Type = type,
            Value = value,
            Point = point?.Trim(),
            MeasuredAt = Tr.Today,
            NextDue = nextDue ?? Tr.Today.AddYears(1),
            Note = note?.Trim(),
            MeasuredById = userId,
        };
        db.Measurements.Add(m);
        await db.SaveChangesAsync();
        return m;
    }

    /// <summary>İmza: yalnızca PNG data URL, en fazla ~400 KB.</summary>
    public async Task SaveSignatureAsync(int jobId, string? dataUrl, string? signedBy)
    {
        const string prefix = "data:image/png;base64,";
        if (string.IsNullOrEmpty(dataUrl) || !dataUrl.StartsWith(prefix) || dataUrl.Length > 550_000)
            throw new JobException("İmza alınamadı.");
        try { Convert.FromBase64String(dataUrl[prefix.Length..]); }
        catch (FormatException) { throw new JobException("İmza verisi bozuk."); }
        var job = await db.Jobs.FindAsync(jobId) ?? throw new JobException("İş bulunamadı.");
        job.SignatureDataUrl = dataUrl;
        job.SignedBy = string.IsNullOrWhiteSpace(signedBy) ? null : signedBy.Trim();
        await db.SaveChangesAsync();
    }
}
