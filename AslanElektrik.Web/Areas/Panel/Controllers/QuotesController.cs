using System.ComponentModel.DataAnnotations;
using System.Text;
using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Areas.Panel.Controllers;

public class QuoteItemForm
{
    public int? ProductId { get; set; }
    public string? Description { get; set; }
    public decimal Qty { get; set; }
    public string? Unit { get; set; }
    public decimal UnitPrice { get; set; }
    public decimal UnitCost { get; set; }
}

public class QuoteForm
{
    public int? Id { get; set; }
    [Required(ErrorMessage = "Teklif başlığı gerekli."), MaxLength(150)] public string Title { get; set; } = "";
    public int? CustomerId { get; set; }
    [MaxLength(150)] public string? CustomerName { get; set; }
    [MaxLength(30)] public string? CustomerPhone { get; set; }
    [MaxLength(300)] public string? Address { get; set; }
    public DateOnly? ValidUntil { get; set; }
    [MaxLength(200)] public string? PaymentTerms { get; set; }
    [Range(0, 100)] public decimal VatRate { get; set; } = 20;
    [MaxLength(3000)] public string? Notes { get; set; }
    public bool IsTemplate { get; set; }
    public int? RequestId { get; set; }
    public List<QuoteItemForm> Items { get; set; } = [];
}

[Route("panel/teklifler")]
public class QuotesController(AppDbContext db, Numbering numbering, JobService jobs, SiteSettings settings) : PanelController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(QuoteStatus? durum, bool sablon = false, string? q = null)
    {
        var query = db.Quotes.Include(x => x.Customer).Include(x => x.Items).Where(x => x.IsTemplate == sablon);
        if (durum != null) query = query.Where(x => x.Status == durum);
        if (!string.IsNullOrWhiteSpace(q))
        {
            var like = $"%{q.Trim()}%";
            query = query.Where(x => EF.Functions.ILike(x.No, like) || EF.Functions.ILike(x.Title, like)
                || (x.CustomerName != null && EF.Functions.ILike(x.CustomerName, like)) || (x.Customer != null && EF.Functions.ILike(x.Customer.Name, like)));
        }
        ViewData["Counts"] = await db.Quotes.Where(x => !x.IsTemplate).GroupBy(x => x.Status).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C);
        ViewData["Templates"] = await db.Quotes.CountAsync(x => x.IsTemplate);
        ViewData["Status"] = durum;
        ViewData["Template"] = sablon;
        ViewData["Q"] = q;
        ViewData["Title"] = "Teklif & Fatura";
        return View(await query.OrderByDescending(x => x.CreatedAt).Take(200).ToListAsync());
    }

    [HttpGet("yeni")]
    public async Task<IActionResult> Create(int? musteri, int? talep, int? sablon, bool yeniSablon = false)
    {
        var s = await settings.AllAsync();
        var form = new QuoteForm
        {
            CustomerId = musteri,
            VatRate = Tr.ParseDecimal(s.Get("vat_rate")) ?? 20,
            ValidUntil = Tr.Today.AddDays(int.TryParse(s.Get("quote_validity_days"), out var d) ? d : 15),
            PaymentTerms = s.Get("quote_payment_terms"),
            Notes = s.Get("quote_notes"),
            IsTemplate = yeniSablon,
        };
        if (musteri is int cid && await db.Customers.FindAsync(cid) is { } c) form.Address = c.Address;
        if (talep is int rid && await db.ContactRequests.FindAsync(rid) is { } r)
        {
            form.RequestId = rid;
            form.Title = r.ServiceName ?? "Elektrik işi teklifi";
            form.CustomerId = r.CustomerId;
            if (r.CustomerId == null) { form.CustomerName = r.Name; form.CustomerPhone = r.Phone; }
        }
        if (sablon is int tid && await db.Quotes.Include(x => x.Items).FirstOrDefaultAsync(x => x.Id == tid) is { } t)
        {
            form.Title = string.IsNullOrEmpty(form.Title) ? t.Title : form.Title;
            form.Items = t.Items.OrderBy(i => i.Sort).Select(i => new QuoteItemForm { ProductId = i.ProductId, Description = i.Description, Qty = i.Qty, Unit = i.Unit, UnitPrice = i.UnitPrice, UnitCost = i.UnitCost }).ToList();
            form.Notes = t.Notes ?? form.Notes;
            form.PaymentTerms = t.PaymentTerms ?? form.PaymentTerms;
        }
        if (form.Items.Count == 0) form.Items.Add(new QuoteItemForm { Qty = 1, Unit = "adet" });
        await Lookups();
        ViewData["Title"] = form.IsTemplate ? "Yeni şablon" : "Yeni teklif";
        return View("Edit", form);
    }

    [HttpPost("yeni")]
    public async Task<IActionResult> Create(QuoteForm form)
    {
        Clean(form);
        if (!ModelState.IsValid) { await Lookups(); ViewData["Title"] = "Yeni teklif"; return View("Edit", form); }
        var quote = new Quote { No = form.IsTemplate ? "ŞABLON" : await numbering.NextQuoteNoAsync(), IsTemplate = form.IsTemplate };
        await Apply(quote, form);
        db.Quotes.Add(quote);
        await db.SaveChangesAsync();
        if (form.RequestId is int rid && await db.ContactRequests.FindAsync(rid) is { } r)
        {
            r.Status = RequestStatus.TeklifVerildi;
            r.CustomerId ??= quote.CustomerId;
            await db.SaveChangesAsync();
        }
        Success(quote.IsTemplate ? "Şablon kaydedildi." : $"Teklif {quote.No} oluşturuldu.");
        return Redirect(quote.IsTemplate ? "/panel/teklifler?sablon=true" : $"/panel/teklifler/{quote.Id}");
    }

    [HttpGet("{id:int}/duzenle")]
    public async Task<IActionResult> Edit(int id)
    {
        var x = await db.Quotes.Include(q => q.Items).FirstOrDefaultAsync(q => q.Id == id);
        if (x is null) return NotFound();
        var form = new QuoteForm
        {
            Id = x.Id, Title = x.Title, CustomerId = x.CustomerId, CustomerName = x.CustomerName, CustomerPhone = x.CustomerPhone, Address = x.Address,
            ValidUntil = x.ValidUntil, PaymentTerms = x.PaymentTerms, VatRate = x.VatRate, Notes = x.Notes, IsTemplate = x.IsTemplate,
            Items = x.Items.OrderBy(i => i.Sort).Select(i => new QuoteItemForm { ProductId = i.ProductId, Description = i.Description, Qty = i.Qty, Unit = i.Unit, UnitPrice = i.UnitPrice, UnitCost = i.UnitCost }).ToList(),
        };
        await Lookups();
        ViewData["Title"] = $"{x.No} düzenle";
        return View(form);
    }

    [HttpPost("{id:int}/duzenle")]
    public async Task<IActionResult> Edit(int id, QuoteForm form)
    {
        var x = await db.Quotes.Include(q => q.Items).FirstOrDefaultAsync(q => q.Id == id);
        if (x is null) return NotFound();
        form.Id = id;
        form.IsTemplate = x.IsTemplate;
        Clean(form);
        if (!ModelState.IsValid) { await Lookups(); ViewData["Title"] = $"{x.No} düzenle"; return View(form); }
        db.QuoteItems.RemoveRange(x.Items);
        x.Items.Clear();
        await Apply(x, form);
        await db.SaveChangesAsync();
        Success("Teklif güncellendi.");
        return Redirect(x.IsTemplate ? "/panel/teklifler?sablon=true" : $"/panel/teklifler/{id}");
    }

    private void Clean(QuoteForm f)
    {
        f.Items = f.Items.Where(i => !string.IsNullOrWhiteSpace(i.Description)).ToList();
        if (f.Items.Count == 0) ModelState.AddModelError("", "En az bir kalem ekleyin.");
        if (f.Items.Any(i => i.Qty <= 0 || i.UnitPrice < 0 || i.UnitCost < 0)) ModelState.AddModelError("", "Miktar sıfırdan büyük, fiyatlar negatif olmamalı.");
        if (f.Items.Count > 200) ModelState.AddModelError("", "En fazla 200 kalem.");
    }

    private async Task Apply(Quote q, QuoteForm f)
    {
        q.Title = f.Title.Trim();
        q.Address = f.Address?.Trim();
        q.ValidUntil = f.ValidUntil;
        q.PaymentTerms = f.PaymentTerms?.Trim();
        q.VatRate = f.VatRate;
        q.Notes = f.Notes?.Trim();
        if (f.CustomerId is int cid && await db.Customers.FindAsync(cid) is { } c)
        {
            q.CustomerId = cid;
            q.CustomerName = null;
            q.CustomerPhone = null;
            q.Address ??= c.Address;
        }
        else
        {
            q.CustomerId = null;
            q.CustomerName = f.CustomerName?.Trim();
            q.CustomerPhone = f.CustomerPhone?.Trim();
        }
        var i = 0;
        foreach (var it in f.Items)
        {
            var desc = it.Description!.Trim();
            q.Items.Add(new QuoteItem
            {
                ProductId = it.ProductId, Description = desc.Length > 250 ? desc[..250] : desc, Qty = it.Qty,
                Unit = string.IsNullOrWhiteSpace(it.Unit) ? "adet" : it.Unit.Trim()[..Math.Min(20, it.Unit.Trim().Length)],
                UnitPrice = it.UnitPrice, UnitCost = it.UnitCost, Sort = i++,
            });
        }
    }

    private async Task Lookups()
    {
        ViewData["Customers"] = await db.Customers.OrderBy(c => c.Name).Select(c => new Customer { Id = c.Id, Name = c.Name, Phone = c.Phone, Address = c.Address }).ToListAsync();
        ViewData["Products"] = await db.Products.Where(p => p.IsActive).OrderBy(p => p.Name).ToListAsync();
        ViewData["TemplatesList"] = await db.Quotes.Where(q => q.IsTemplate).OrderBy(q => q.Title).Select(q => new Quote { Id = q.Id, Title = q.Title }).ToListAsync();
    }

    private Task<Quote?> Load(int id) => db.Quotes.Include(q => q.Customer).Include(q => q.Items.OrderBy(i => i.Sort)).FirstOrDefaultAsync(q => q.Id == id);

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var q = await Load(id);
        if (q is null) return NotFound();
        ViewData["Title"] = $"{q.No} · {q.Title}";
        return View(q);
    }

    [HttpGet("{id:int}/yazdir")]
    public async Task<IActionResult> Print(int id)
    {
        var q = await Load(id);
        if (q is null) return NotFound();
        ViewData["Title"] = $"Teklif {q.No}";
        return View(q);
    }

    [HttpPost("{id:int}/durum")]
    public async Task<IActionResult> SetStatus(int id, QuoteStatus status)
    {
        var q = await db.Quotes.FindAsync(id);
        if (q is null) return NotFound();
        q.Status = status;
        if (status == QuoteStatus.Gonderildi) q.SentAt ??= DateTime.UtcNow;
        await db.SaveChangesAsync();
        Success($"Teklif durumu: {Tr.Label(status)}");
        return BackTo($"/panel/teklifler/{id}");
    }

    /// <summary>WhatsApp ile gönder: durumu "gönderildi" yapar ve özet mesajla WhatsApp'ı açar.</summary>
    [HttpPost("{id:int}/whatsapp")]
    public async Task<IActionResult> WhatsApp(int id)
    {
        var q = await Load(id);
        if (q is null) return NotFound();
        var phone = q.Customer?.Phone ?? q.CustomerPhone;
        if (string.IsNullOrWhiteSpace(phone)) { Error("Müşterinin telefonu yok."); return Redirect($"/panel/teklifler/{id}"); }
        if (q.Status == QuoteStatus.Taslak) { q.Status = QuoteStatus.Gonderildi; q.SentAt = DateTime.UtcNow; await db.SaveChangesAsync(); }

        var sb = new StringBuilder();
        sb.AppendLine($"Merhaba {q.DisplayCustomer},");
        sb.AppendLine($"Aslaneroğlu Elektrik olarak *{q.Title}* için teklifimiz ({q.No}):");
        sb.AppendLine();
        foreach (var i in q.Items) sb.AppendLine($"• {i.Description} — {Tr.Num(i.Qty)} {i.Unit} × {Tr.Money(i.UnitPrice)}");
        sb.AppendLine();
        sb.AppendLine($"Ara toplam: {Tr.Money(q.SubTotal)}");
        sb.AppendLine($"KDV %{Tr.Num(q.VatRate)}: {Tr.Money(q.VatAmount)}");
        sb.AppendLine($"*Genel toplam: {Tr.Money(q.GrandTotal)}*");
        if (q.ValidUntil != null) sb.AppendLine($"Geçerlilik: {Tr.Date(q.ValidUntil)}");
        if (!string.IsNullOrWhiteSpace(q.PaymentTerms)) sb.AppendLine($"Ödeme: {q.PaymentTerms}");
        sb.AppendLine();
        sb.Append("Sorularınız için bu numaradan bize ulaşabilirsiniz.");
        return Redirect($"https://wa.me/{Tr.WhatsAppNumber(phone)}?text={Uri.EscapeDataString(sb.ToString())}");
    }

    /// <summary>Kabul edilen tekliften iş emri oluşturur.</summary>
    [HttpPost("{id:int}/ise-donustur")]
    public async Task<IActionResult> ToJob(int id)
    {
        var q = await Load(id);
        if (q is null || q.IsTemplate) return NotFound();
        if (q.JobId != null) return Redirect($"/panel/isler/{q.JobId}");
        var s = await settings.AllAsync();
        int? customerId = q.CustomerId;
        if (customerId == null && !string.IsNullOrWhiteSpace(q.CustomerName))
        {
            var c = new Customer { Name = q.CustomerName, Phone = q.CustomerPhone, Address = q.Address };
            db.Customers.Add(c);
            await db.SaveChangesAsync();
            customerId = c.Id;
            q.CustomerId = c.Id;
        }
        var desc = new StringBuilder($"Teklif {q.No} kapsamı:\n");
        foreach (var i in q.Items) desc.AppendLine($"- {i.Description} ({Tr.Num(i.Qty)} {i.Unit})");
        var job = new Job
        {
            Title = q.Title, CustomerId = customerId, Address = q.Address, ContactPhone = q.Customer?.Phone ?? q.CustomerPhone,
            Description = desc.ToString().Trim(), QuoteId = q.Id, VatRate = q.VatRate,
            LaborRate = Tr.ParseDecimal(s.Get("labor_rate")) ?? 0, LaborCostRate = Tr.ParseDecimal(s.Get("labor_cost_rate")) ?? 0,
        };
        await jobs.CreateAsync(job);
        q.JobId = job.Id;
        q.Status = QuoteStatus.IseDonustu;
        await db.SaveChangesAsync();
        Success($"İş emri {job.No} oluşturuldu. Malzemeleri kullandıkça iş emrine ekleyin (stoktan düşülür).");
        return Redirect($"/panel/isler/{job.Id}");
    }

    [HttpPost("{id:int}/kopyala")]
    public async Task<IActionResult> Duplicate(int id, bool asTemplate = false)
    {
        var src = await Load(id);
        if (src is null) return NotFound();
        var s = await settings.AllAsync();
        var copy = new Quote
        {
            No = asTemplate ? "ŞABLON" : await numbering.NextQuoteNoAsync(), IsTemplate = asTemplate, Title = src.Title,
            CustomerId = asTemplate ? null : src.CustomerId, CustomerName = asTemplate ? null : src.CustomerName, CustomerPhone = asTemplate ? null : src.CustomerPhone,
            Address = asTemplate ? null : src.Address, PaymentTerms = src.PaymentTerms, VatRate = src.VatRate, Notes = src.Notes,
            ValidUntil = asTemplate ? null : Tr.Today.AddDays(int.TryParse(s.Get("quote_validity_days"), out var d) ? d : 15),
            Items = src.Items.Select(i => new QuoteItem { ProductId = i.ProductId, Description = i.Description, Qty = i.Qty, Unit = i.Unit, UnitPrice = i.UnitPrice, UnitCost = i.UnitCost, Sort = i.Sort }).ToList(),
        };
        db.Quotes.Add(copy);
        await db.SaveChangesAsync();
        Success(asTemplate ? "Şablon olarak kaydedildi." : $"Kopya oluşturuldu: {copy.No}");
        return Redirect(asTemplate ? "/panel/teklifler?sablon=true" : $"/panel/teklifler/{copy.Id}/duzenle");
    }

    [HttpPost("{id:int}/sil")]
    public async Task<IActionResult> Delete(int id)
    {
        var q = await db.Quotes.FindAsync(id);
        if (q is null) return NotFound();
        // İşe dönüşmüşse iş emri kalır, yalnızca teklif bağlantısı kalkar
        await db.Jobs.Where(j => j.QuoteId == id).ExecuteUpdateAsync(s => s.SetProperty(j => j.QuoteId, (int?)null));
        db.Quotes.Remove(q);
        await db.SaveChangesAsync();
        Success(q.IsTemplate ? "Şablon silindi." : $"{q.No} silindi.");
        return BackToList(q.IsTemplate ? "/panel/teklifler?sablon=true" : "/panel/teklifler", $"/panel/teklifler/{id}");
    }
}
