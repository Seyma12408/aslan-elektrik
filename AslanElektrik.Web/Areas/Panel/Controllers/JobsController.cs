using System.ComponentModel.DataAnnotations;
using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Areas.Panel.Controllers;

public class JobForm
{
    public int? Id { get; set; }
    [Required(ErrorMessage = "İş başlığı gerekli."), MaxLength(150)] public string Title { get; set; } = "";
    public JobType Type { get; set; } = JobType.Tesisat;
    public JobPriority Priority { get; set; } = JobPriority.Normal;
    public JobStatus Status { get; set; } = JobStatus.Bekliyor;
    public int? CustomerId { get; set; }
    [MaxLength(150)] public string? NewCustomerName { get; set; }
    [MaxLength(30)] public string? NewCustomerPhone { get; set; }
    [MaxLength(300)] public string? Address { get; set; }
    [MaxLength(30)] public string? ContactPhone { get; set; }
    public string? TechnicianId { get; set; }
    public DateTime? ScheduledStart { get; set; }   // yerel saat (datetime-local)
    [Range(15, 1440, ErrorMessage = "Süre 15 dk ile 24 saat arasında olmalı.")] public int DurationMinutes { get; set; } = 120;
    [MaxLength(4000)] public string? Description { get; set; }
    public decimal LaborRate { get; set; }
    public int? QuoteId { get; set; }
    public int? RequestId { get; set; }
}

public class JobListVm
{
    public List<Job> Jobs { get; set; } = [];
    public Dictionary<JobStatus, int> Counts { get; set; } = [];
    public List<AppUser> Technicians { get; set; } = [];
    public JobStatus? Status { get; set; }
    public JobType? Type { get; set; }
    public JobPriority? Priority { get; set; }
    public string? Technician { get; set; }
    public string? Q { get; set; }
    public bool Open { get; set; }
    public int Page { get; set; }
    public int Pages { get; set; }
}

[Route("panel/isler")]
public class JobsController(AppDbContext db, JobService jobs, SiteSettings settings, FileStorage files) : PanelController
{
    private const int PageSize = 30;

    [HttpGet("")]
    public async Task<IActionResult> Index(JobStatus? durum, JobType? tip, JobPriority? oncelik, string? teknisyen, string? q, bool acik = false, int sayfa = 1)
    {
        var query = db.Jobs.Include(j => j.Customer).Include(j => j.Technician).AsQueryable();
        if (durum != null) query = query.Where(j => j.Status == durum);
        if (acik) query = query.Where(j => j.Status != JobStatus.Tamamlandi && j.Status != JobStatus.Iptal);
        if (tip != null) query = query.Where(j => j.Type == tip);
        if (oncelik != null) query = query.Where(j => j.Priority == oncelik && j.Status != JobStatus.Tamamlandi && j.Status != JobStatus.Iptal);
        if (!string.IsNullOrEmpty(teknisyen)) query = query.Where(j => j.TechnicianId == teknisyen);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var like = $"%{q.Trim()}%";
            query = query.Where(j => EF.Functions.ILike(j.No, like) || EF.Functions.ILike(j.Title, like)
                || (j.Address != null && EF.Functions.ILike(j.Address, like)) || (j.Customer != null && EF.Functions.ILike(j.Customer.Name, like)));
        }
        var total = await query.CountAsync();
        var vm = new JobListVm
        {
            Status = durum, Type = tip, Priority = oncelik, Technician = teknisyen, Q = q, Open = acik,
            Page = Math.Max(1, sayfa), Pages = Math.Max(1, (int)Math.Ceiling(total / (double)PageSize)),
            Counts = await db.Jobs.GroupBy(j => j.Status).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C),
            Technicians = await Technicians(),
        };
        vm.Jobs = await query
            .OrderBy(j => j.Status == JobStatus.Tamamlandi || j.Status == JobStatus.Iptal)
            .ThenByDescending(j => j.Priority)
            .ThenByDescending(j => j.ScheduledStart ?? j.CreatedAt)
            .Skip((vm.Page - 1) * PageSize).Take(PageSize).ToListAsync();
        ViewData["Title"] = "İş Emirleri";
        return View(vm);
    }

    [HttpGet("yeni")]
    public async Task<IActionResult> Create(int? musteri, DateOnly? gun, int? talep)
    {
        var s = await settings.AllAsync();
        var form = new JobForm
        {
            CustomerId = musteri,
            LaborRate = Tr.ParseDecimal(s.Get("labor_rate")) ?? 0,
            ScheduledStart = gun?.ToDateTime(new TimeOnly(9, 0)),
        };
        if (musteri is int cid && await db.Customers.FindAsync(cid) is { } c)
        {
            form.Address = c.Address;
            form.ContactPhone = c.Phone;
        }
        if (talep is int rid && await db.ContactRequests.FindAsync(rid) is { } r)
        {
            form.RequestId = rid;
            form.Title = r.ServiceName ?? "Servis talebi";
            form.Description = r.Message;
            form.Priority = r.IsUrgent ? JobPriority.Acil : JobPriority.Normal;
            form.Type = r.IsUrgent ? JobType.Ariza : JobType.Tesisat;
            form.ContactPhone = r.Phone;
            if (r.CustomerId != null) form.CustomerId = r.CustomerId;
            else { form.NewCustomerName = r.Name; form.NewCustomerPhone = r.Phone; }
        }
        await FillLookups();
        ViewData["Title"] = "Yeni iş emri";
        return View("Edit", form);
    }

    [HttpPost("yeni")]
    public async Task<IActionResult> Create(JobForm form)
    {
        if (!ModelState.IsValid) { await FillLookups(); ViewData["Title"] = "Yeni iş emri"; return View("Edit", form); }
        var job = new Job();
        await Apply(job, form);
        var s = await settings.AllAsync();
        job.LaborCostRate = Tr.ParseDecimal(s.Get("labor_cost_rate")) ?? 0;
        job.VatRate = Tr.ParseDecimal(s.Get("vat_rate")) ?? 20;
        job.QuoteId = form.QuoteId;
        await jobs.CreateAsync(job);

        if (form.RequestId is int rid && await db.ContactRequests.FindAsync(rid) is { } r)
        {
            r.Status = RequestStatus.IseDonustu;
            r.JobId = job.Id;
            r.CustomerId ??= job.CustomerId;
            await db.SaveChangesAsync();
        }
        Success($"İş emri {job.No} oluşturuldu.");
        return Redirect($"/panel/isler/{job.Id}");
    }

    [HttpGet("{id:int}/duzenle")]
    public async Task<IActionResult> Edit(int id)
    {
        var j = await db.Jobs.FindAsync(id);
        if (j is null) return NotFound();
        var form = new JobForm
        {
            Id = j.Id, Title = j.Title, Type = j.Type, Priority = j.Priority, Status = j.Status, CustomerId = j.CustomerId,
            Address = j.Address, ContactPhone = j.ContactPhone, TechnicianId = j.TechnicianId,
            ScheduledStart = j.ScheduledStart is null ? null : Tr.ToLocal(j.ScheduledStart.Value),
            DurationMinutes = j.DurationMinutes, Description = j.Description, LaborRate = j.LaborRate,
        };
        await FillLookups();
        ViewData["Title"] = $"{j.No} düzenle";
        return View(form);
    }

    [HttpPost("{id:int}/duzenle")]
    public async Task<IActionResult> Edit(int id, JobForm form)
    {
        var j = await db.Jobs.FindAsync(id);
        if (j is null) return NotFound();
        form.Id = id;
        if (!ModelState.IsValid) { await FillLookups(); ViewData["Title"] = $"{j.No} düzenle"; return View(form); }
        await Apply(j, form);
        await db.SaveChangesAsync();
        Success("İş emri güncellendi.");
        return Redirect($"/panel/isler/{id}");
    }

    private async Task Apply(Job job, JobForm f)
    {
        job.Title = f.Title.Trim();
        job.Type = f.Type;
        job.Priority = f.Priority;
        job.Address = f.Address?.Trim();
        job.ContactPhone = f.ContactPhone?.Trim();
        job.Description = f.Description?.Trim();
        job.DurationMinutes = f.DurationMinutes;
        job.LaborRate = f.LaborRate;
        job.TechnicianId = string.IsNullOrEmpty(f.TechnicianId) ? null : f.TechnicianId;
        job.ScheduledStart = LocalToUtc(f.ScheduledStart);

        if (f.CustomerId is null && !string.IsNullOrWhiteSpace(f.NewCustomerName))
        {
            var c = new Customer { Name = f.NewCustomerName.Trim(), Phone = f.NewCustomerPhone?.Trim(), Address = f.Address?.Trim() };
            db.Customers.Add(c);
            await db.SaveChangesAsync();
            job.CustomerId = c.Id;
        }
        else job.CustomerId = f.CustomerId;
        if (string.IsNullOrEmpty(job.ContactPhone) && job.CustomerId != null)
            job.ContactPhone = await db.Customers.Where(c => c.Id == job.CustomerId).Select(c => c.Phone).FirstOrDefaultAsync();

        // Durum: düzenlemede seçilen durum; planlama bilgisine göre otomatik
        if (f.Id != null && f.Status != job.Status && f.Status is not JobStatus.Tamamlandi) job.Status = f.Status;
        if (job.Status == JobStatus.Bekliyor && job.TechnicianId != null && job.ScheduledStart != null) job.Status = JobStatus.Planlandi;
        if (job.Status == JobStatus.Planlandi && (job.TechnicianId == null || job.ScheduledStart == null)) job.Status = JobStatus.Bekliyor;
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var job = await jobs.Full().FirstOrDefaultAsync(j => j.Id == id);
        if (job is null) return NotFound();
        ViewData["Products"] = await db.Products.Where(p => p.IsActive).OrderBy(p => p.Name).ToListAsync();
        ViewData["Locations"] = await db.StockLocations.Where(l => l.IsActive).OrderBy(l => l.Kind == LocationKind.Arac).ThenBy(l => l.Sort).ToListAsync();
        ViewData["Title"] = $"{job.No} · {job.Title}";
        return View(job);
    }

    [HttpPost("{id:int}/durum")]
    public async Task<IActionResult> SetStatus(int id, JobStatus status)
    {
        var job = await db.Jobs.FindAsync(id);
        if (job is null) return NotFound();
        try
        {
            await jobs.SetStatusAsync(job, status);
            Success($"Durum: {Tr.Label(status)}");
        }
        catch (JobException ex) { Error(ex.Message); }
        return BackTo($"/panel/isler/{id}");
    }

    [HttpPost("{id:int}/kontrol/{itemId:int}")]
    public async Task<IActionResult> Toggle(int id, int itemId, bool done)
    {
        try { await jobs.ToggleChecklistAsync(id, itemId, done); }
        catch (JobException ex) { Error(ex.Message); }
        return Redirect($"/panel/isler/{id}#kontrol");
    }

    [HttpPost("{id:int}/kontrol")]
    public async Task<IActionResult> AddCheck(int id, string text, bool safety)
    {
        await jobs.AddChecklistAsync(id, text ?? "", safety);
        return Redirect($"/panel/isler/{id}#kontrol");
    }

    [HttpPost("{id:int}/kontrol/{itemId:int}/sil")]
    public async Task<IActionResult> DeleteCheck(int id, int itemId)
    {
        var item = await db.JobChecklistItems.FirstOrDefaultAsync(c => c.Id == itemId && c.JobId == id);
        if (item != null)
        {
            if (item.IsSafety && !IsAdmin) Error("Güvenlik adımlarını yalnızca yönetici kaldırabilir.");
            else { db.JobChecklistItems.Remove(item); await db.SaveChangesAsync(); }
        }
        return Redirect($"/panel/isler/{id}#kontrol");
    }

    [HttpPost("{id:int}/malzeme")]
    public async Task<IActionResult> AddMaterial(int id, int? productId, int? locationId, string? name, decimal qty, string? unit, decimal? unitPrice, bool force = false)
    {
        try
        {
            await jobs.AddMaterialAsync(id, productId, locationId, name, qty, unit, unitPrice, UserId, force);
            Success("Malzeme eklendi" + (productId != null ? ", stoktan düşüldü." : "."));
        }
        catch (StockException ex) when (ex.NeedsForce)
        {
            Error(ex.Message + " Yine de eklemek için “stok eksiye düşsün” seçeneğini işaretleyin.");
        }
        catch (Exception ex) when (ex is JobException or StockException) { Error(ex.Message); }
        return Redirect($"/panel/isler/{id}#malzeme");
    }

    [HttpPost("{id:int}/malzeme/{mid:int}/sil")]
    public async Task<IActionResult> DeleteMaterial(int id, int mid)
    {
        try { await jobs.RemoveMaterialAsync(id, mid, UserId); Success("Malzeme kaldırıldı; stoktan düşüldüyse iade edildi."); }
        catch (Exception ex) when (ex is JobException or StockException) { Error(ex.Message); }
        return Redirect($"/panel/isler/{id}#malzeme");
    }

    [HttpPost("{id:int}/ucret")]
    public async Task<IActionResult> Pricing(int id, decimal laborHours, decimal laborRate, decimal laborCostRate, decimal vatRate, decimal paidAmount)
    {
        var job = await db.Jobs.FindAsync(id);
        if (job is null) return NotFound();
        if (laborHours < 0 || laborRate < 0 || laborCostRate < 0 || vatRate < 0 || vatRate > 100 || paidAmount < 0)
        {
            Error("Geçersiz değer.");
            return Redirect($"/panel/isler/{id}#ucret");
        }
        job.LaborHours = laborHours;
        job.LaborRate = laborRate;
        job.LaborCostRate = laborCostRate;
        job.VatRate = vatRate;
        job.PaidAmount = paidAmount;
        await db.SaveChangesAsync();
        Success("Ücret bilgileri kaydedildi.");
        return Redirect($"/panel/isler/{id}#ucret");
    }

    [HttpPost("{id:int}/foto"), RequestSizeLimit(60_000_000)]
    public async Task<IActionResult> AddPhotos(int id, List<IFormFile> files, PhotoKind kind, string? caption)
    {
        if (!await db.Jobs.AnyAsync(j => j.Id == id)) return NotFound();
        var n = await jobs.AddPhotosAsync(id, files, kind, caption);
        if (n == 0) Error("Fotoğraf yüklenemedi (JPG, PNG veya WEBP, en fazla 10 MB)."); else Success($"{n} fotoğraf eklendi.");
        return Redirect($"/panel/isler/{id}#foto");
    }

    [HttpPost("{id:int}/foto/{pid:int}/sil")]
    public async Task<IActionResult> DeletePhoto(int id, int pid)
    {
        await jobs.DeletePhotoAsync(id, pid);
        return Redirect($"/panel/isler/{id}#foto");
    }

    [HttpPost("{id:int}/olcum")]
    public async Task<IActionResult> AddMeasurement(int id, MeasurementType type, decimal value, string? point, DateOnly? nextDue, string? note)
    {
        try
        {
            var m = await jobs.AddMeasurementAsync(id, type, value, point, nextDue, note, UserId);
            if (m.IsOk) Success($"Ölçüm kaydedildi: {Tr.Num(value)} {MeasurementRules.Unit(type)} — uygun.");
            else Error($"Ölçüm kaydedildi ancak sınır dışı: {Tr.Num(value)} {MeasurementRules.Unit(type)} (sınır {MeasurementRules.Limit(type)}).");
        }
        catch (JobException ex) { Error(ex.Message); }
        return Redirect($"/panel/isler/{id}#olcum");
    }

    [HttpPost("{id:int}/olcum/{mid:int}/sil")]
    public async Task<IActionResult> DeleteMeasurement(int id, int mid)
    {
        var m = await db.Measurements.FirstOrDefaultAsync(x => x.Id == mid && x.JobId == id);
        if (m != null) { db.Measurements.Remove(m); await db.SaveChangesAsync(); }
        return Redirect($"/panel/isler/{id}#olcum");
    }

    [HttpPost("{id:int}/imza")]
    public async Task<IActionResult> Sign(int id, string? dataUrl, string? signedBy)
    {
        try { await jobs.SaveSignatureAsync(id, dataUrl, signedBy); Success("Müşteri imzası kaydedildi."); }
        catch (JobException ex) { Error(ex.Message); }
        return Redirect($"/panel/isler/{id}#imza");
    }

    [HttpPost("{id:int}/imza/sil")]
    public async Task<IActionResult> ClearSignature(int id)
    {
        var job = await db.Jobs.FindAsync(id);
        if (job is null) return NotFound();
        job.SignatureDataUrl = null;
        job.SignedBy = null;
        await db.SaveChangesAsync();
        return Redirect($"/panel/isler/{id}#imza");
    }

    [HttpGet("{id:int}/rapor")]
    public async Task<IActionResult> Report(int id)
    {
        var job = await jobs.Full().FirstOrDefaultAsync(j => j.Id == id);
        if (job is null) return NotFound();
        ViewData["Title"] = $"Servis raporu {job.No}";
        return View(job);
    }

    [HttpPost("{id:int}/kopyala")]
    public async Task<IActionResult> Duplicate(int id)
    {
        var src = await db.Jobs.FindAsync(id);
        if (src is null) return NotFound();
        var copy = new Job
        {
            Title = src.Title, Type = src.Type, Priority = src.Priority, CustomerId = src.CustomerId, Address = src.Address,
            ContactPhone = src.ContactPhone, DurationMinutes = src.DurationMinutes, Description = src.Description,
            LaborRate = src.LaborRate, LaborCostRate = src.LaborCostRate, VatRate = src.VatRate,
        };
        await jobs.CreateAsync(copy);
        Success($"Kopya oluşturuldu: {copy.No}");
        return Redirect($"/panel/isler/{copy.Id}");
    }

    [HttpPost("{id:int}/sil")]
    public async Task<IActionResult> Delete(int id)
    {
        var job = await db.Jobs.Include(j => j.Materials).Include(j => j.Photos).FirstOrDefaultAsync(j => j.Id == id);
        if (job is null) return NotFound();
        if (!IsAdmin) { Error("İş emrini yalnızca yönetici silebilir. Bunun yerine iptal edebilirsiniz."); return BackTo($"/panel/isler/{id}"); }
        // Stoktan düşülen malzemeler stoğa iade edilir
        foreach (var m in job.Materials.Where(m => m.ProductId != null && m.LocationId != null).ToList())
            await jobs.RemoveMaterialAsync(id, m.Id, UserId);
        await db.Quotes.Where(q => q.JobId == id).ExecuteUpdateAsync(s => s.SetProperty(q => q.JobId, (int?)null));
        foreach (var p in job.Photos) files.Delete(p.Path);
        await db.StockMovements.Where(m => m.JobId == id).ExecuteUpdateAsync(s => s.SetProperty(m => m.JobId, (int?)null));
        await db.ContactRequests.Where(r => r.JobId == id).ExecuteUpdateAsync(s => s.SetProperty(r => r.JobId, (int?)null));
        db.Jobs.Remove(job);
        await db.SaveChangesAsync();
        Success($"{job.No} silindi.");
        return BackToList("/panel/isler", $"/panel/isler/{id}");
    }

    private Task<List<AppUser>> Technicians() =>
        db.Users.Where(u => u.IsActive).OrderByDescending(u => u.IsTechnician).ThenBy(u => u.FullName).ToListAsync();

    private async Task FillLookups()
    {
        ViewData["Technicians"] = await Technicians();
        ViewData["Customers"] = await db.Customers.OrderBy(c => c.Name).Select(c => new Customer { Id = c.Id, Name = c.Name, Phone = c.Phone, Address = c.Address }).ToListAsync();
    }
}
