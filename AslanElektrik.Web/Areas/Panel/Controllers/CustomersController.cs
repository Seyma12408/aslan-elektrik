using System.Text;
using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Areas.Panel.Controllers;

public record CustomerRow(Customer Customer, int Jobs, DateTime? LastJob);

public class CustomerCardVm
{
    public Customer Customer { get; set; } = default!;
    public List<Job> Jobs { get; set; } = [];
    public List<Quote> Quotes { get; set; } = [];
    public List<Measurement> Measurements { get; set; } = [];
    public List<ContactRequest> Requests { get; set; } = [];
    public decimal Revenue { get; set; }
    public decimal Balance { get; set; }
    public List<AlertItem> Reminders { get; set; } = [];
}

[Route("panel/musteriler")]
public class CustomersController(AppDbContext db) : PanelController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(string? q, CustomerType? tip, int sayfa = 1)
    {
        var query = db.Customers.AsQueryable();
        if (tip != null) query = query.Where(c => c.Type == tip);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var like = $"%{q.Trim()}%";
            query = query.Where(c => EF.Functions.ILike(c.Name, like) || (c.Phone != null && EF.Functions.ILike(c.Phone, like))
                || (c.Address != null && EF.Functions.ILike(c.Address, like)) || (c.District != null && EF.Functions.ILike(c.District, like)));
        }
        var total = await query.CountAsync();
        var page = Math.Max(1, sayfa);
        var rows = await query.OrderBy(c => c.Name).Skip((page - 1) * 40).Take(40)
            .Select(c => new CustomerRow(c, c.Jobs.Count, c.Jobs.Max(j => (DateTime?)(j.CompletedAt ?? j.ScheduledStart ?? j.CreatedAt))))
            .ToListAsync();
        ViewData["Q"] = q;
        ViewData["Type"] = tip;
        ViewData["Total"] = total;
        ViewData["Pager"] = (page, Math.Max(1, (int)Math.Ceiling(total / 40.0)));
        ViewData["Title"] = "Müşteriler";
        return View(rows);
    }

    [HttpGet("yeni")]
    public IActionResult Create() { ViewData["Title"] = "Yeni müşteri"; return View("Edit", new Customer()); }

    [HttpPost("yeni")]
    public async Task<IActionResult> Create(Customer form)
    {
        var c = new Customer();
        if (!await Bind(c)) { ViewData["Title"] = "Yeni müşteri"; return View("Edit", c); }
        db.Customers.Add(c);
        await db.SaveChangesAsync();
        Success("Müşteri kaydedildi.");
        return Redirect($"/panel/musteriler/{c.Id}");
    }

    [HttpGet("{id:int}/duzenle")]
    public async Task<IActionResult> Edit(int id)
    {
        var c = await db.Customers.FindAsync(id);
        if (c is null) return NotFound();
        ViewData["Title"] = $"{c.Name} düzenle";
        return View(c);
    }

    [HttpPost("{id:int}/duzenle")]
    public async Task<IActionResult> Edit(int id, Customer form)
    {
        var c = await db.Customers.FindAsync(id);
        if (c is null) return NotFound();
        if (!await Bind(c)) { ViewData["Title"] = $"{c.Name} düzenle"; return View(c); }
        await db.SaveChangesAsync();
        Success("Müşteri güncellendi.");
        return Redirect($"/panel/musteriler/{id}");
    }

    // Yalnızca izin verilen alanlar bağlanır (fazla alan gönderimine karşı)
    private async Task<bool> Bind(Customer c)
    {
        await TryUpdateModelAsync(c, "", x => x.Name, x => x.Type, x => x.Phone, x => x.Email, x => x.Address, x => x.District,
            x => x.TaxNumber, x => x.TaxOffice, x => x.Notes, x => x.ContractRenewal);
        foreach (var k in ModelState.Keys.Where(k => k is "Jobs" or "Quotes" or "Equipment").ToList()) ModelState.Remove(k);
        if (string.IsNullOrWhiteSpace(c.Name)) ModelState.AddModelError(nameof(c.Name), "Müşteri adı gerekli.");
        c.Name = c.Name?.Trim() ?? "";
        return ModelState.IsValid;
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var c = await db.Customers.Include(x => x.Equipment.OrderBy(e => e.Name)).FirstOrDefaultAsync(x => x.Id == id);
        if (c is null) return NotFound();
        var vm = new CustomerCardVm
        {
            Customer = c,
            Jobs = await db.Jobs.Include(j => j.Technician).Include(j => j.Materials).Where(j => j.CustomerId == id)
                .OrderByDescending(j => j.ScheduledStart ?? j.CreatedAt).AsSplitQuery().ToListAsync(),
            Quotes = await db.Quotes.Include(q => q.Items).Where(q => q.CustomerId == id && !q.IsTemplate).OrderByDescending(q => q.CreatedAt).ToListAsync(),
            Measurements = await db.Measurements.Where(m => m.CustomerId == id).OrderByDescending(m => m.MeasuredAt).ThenByDescending(m => m.Id).ToListAsync(),
            Requests = await db.ContactRequests.Where(r => r.CustomerId == id).OrderByDescending(r => r.CreatedAt).ToListAsync(),
        };
        var done = vm.Jobs.Where(j => j.Status == JobStatus.Tamamlandi).ToList();
        vm.Revenue = done.Sum(j => j.GrandTotal);
        vm.Balance = done.Sum(j => Math.Max(0, j.GrandTotal - j.PaidAmount));

        var today = Tr.Today;
        var soon = today.AddDays(45);
        foreach (var e in c.Equipment.Where(e => e.NextMaintenance != null && e.NextMaintenance <= soon))
            vm.Reminders.Add(new AlertItem(e.NextMaintenance < today ? "red" : "amber", "fas fa-tools", $"{e.Name} bakımı", Tr.Date(e.NextMaintenance), null));
        foreach (var m in vm.Measurements.GroupBy(m => m.Type).Select(g => g.First()).Where(m => m.NextDue != null && m.NextDue <= soon))
            vm.Reminders.Add(new AlertItem(m.NextDue < today ? "red" : "blue", "fas fa-tachometer-alt", $"Periyodik {Tr.Label(m.Type).ToLower(Tr.Culture)} ölçümü", Tr.Date(m.NextDue), null));
        if (c.ContractRenewal != null && c.ContractRenewal <= soon)
            vm.Reminders.Add(new AlertItem("amber", "fas fa-file-signature", "Bakım sözleşmesi yenileme", Tr.Date(c.ContractRenewal), null));

        ViewData["Title"] = c.Name;
        return View(vm);
    }

    [HttpPost("{id:int}/ekipman")]
    public async Task<IActionResult> AddEquipment(int id, string name, int? year, DateOnly? nextMaintenance, string? note)
    {
        if (!await db.Customers.AnyAsync(c => c.Id == id)) return NotFound();
        if (string.IsNullOrWhiteSpace(name)) { Error("Ekipman adı gerekli."); return Redirect($"/panel/musteriler/{id}#ekipman"); }
        db.CustomerEquipment.Add(new CustomerEquipment { CustomerId = id, Name = name.Trim(), Year = year, NextMaintenance = nextMaintenance, Note = note?.Trim() });
        await db.SaveChangesAsync();
        Success("Ekipman eklendi.");
        return Redirect($"/panel/musteriler/{id}#ekipman");
    }

    [HttpPost("{id:int}/ekipman/{eid:int}")]
    public async Task<IActionResult> UpdateEquipment(int id, int eid, DateOnly? nextMaintenance)
    {
        var e = await db.CustomerEquipment.FirstOrDefaultAsync(x => x.Id == eid && x.CustomerId == id);
        if (e is null) return NotFound();
        e.NextMaintenance = nextMaintenance;
        await db.SaveChangesAsync();
        Success("Bakım tarihi güncellendi.");
        return Redirect($"/panel/musteriler/{id}#ekipman");
    }

    [HttpPost("{id:int}/ekipman/{eid:int}/sil")]
    public async Task<IActionResult> DeleteEquipment(int id, int eid)
    {
        var e = await db.CustomerEquipment.FirstOrDefaultAsync(x => x.Id == eid && x.CustomerId == id);
        if (e != null) { db.CustomerEquipment.Remove(e); await db.SaveChangesAsync(); }
        return Redirect($"/panel/musteriler/{id}#ekipman");
    }

    [HttpPost("{id:int}/sil")]
    public async Task<IActionResult> Delete(int id)
    {
        var c = await db.Customers.FindAsync(id);
        if (c is null) return NotFound();
        // İş emirleri ve teklifler silinmez: müşteri adı/telefonu üzerlerinde kalır, bağlantı kalkar
        await db.Quotes.Where(q => q.CustomerId == id && q.CustomerName == null).ExecuteUpdateAsync(s => s.SetProperty(q => q.CustomerName, c.Name));
        await db.Quotes.Where(q => q.CustomerId == id && q.CustomerPhone == null).ExecuteUpdateAsync(s => s.SetProperty(q => q.CustomerPhone, c.Phone));
        await db.Jobs.Where(j => j.CustomerId == id && j.ContactPhone == null).ExecuteUpdateAsync(s => s.SetProperty(j => j.ContactPhone, c.Phone));
        db.Customers.Remove(c);
        await db.SaveChangesAsync();
        Success($"“{c.Name}” silindi.");
        return BackToList("/panel/musteriler", $"/panel/musteriler/{id}");
    }

    [HttpGet("csv")]
    public async Task<IActionResult> Csv()
    {
        var list = await db.Customers.OrderBy(c => c.Name).ToListAsync();
        var sb = new StringBuilder("Ad;Tür;Telefon;E-posta;Adres;İlçe;Vergi No;Vergi Dairesi;Sözleşme Yenileme\n");
        foreach (var c in list)
            sb.AppendLine(string.Join(";", new[] { c.Name, Tr.Label(c.Type), c.Phone, c.Email, c.Address, c.District, c.TaxNumber, c.TaxOffice, Tr.Date(c.ContractRenewal) }.Select(Csv)));
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv", $"musteriler-{Tr.Today:yyyyMMdd}.csv");
    }

    internal static string Csv(string? v)
    {
        v ??= "";
        // Formül enjeksiyonuna karşı
        if (v.Length > 0 && "=+-@".Contains(v[0])) v = "'" + v;
        return v.Contains(';') || v.Contains('"') || v.Contains('\n') ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;
    }
}
