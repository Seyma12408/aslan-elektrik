using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Areas.Panel.Controllers;

[Route("panel/talepler")]
public class RequestsController(AppDbContext db) : PanelController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(RequestStatus? durum, int sayfa = 1)
    {
        var q = db.ContactRequests.Include(r => r.Customer).AsQueryable();
        if (durum != null) q = q.Where(r => r.Status == durum);
        else q = q.Where(r => r.Status != RequestStatus.Kapandi);
        var total = await q.CountAsync();
        ViewData["Counts"] = await db.ContactRequests.GroupBy(r => r.Status).Select(g => new { g.Key, C = g.Count() }).ToDictionaryAsync(x => x.Key, x => x.C);
        ViewData["Status"] = durum;
        ViewData["Pager"] = (Math.Max(1, sayfa), Math.Max(1, (int)Math.Ceiling(total / 30.0)));
        ViewData["Title"] = "Talepler";
        return View(await q.OrderBy(r => r.Status == RequestStatus.Yeni ? 0 : 1).ThenByDescending(r => r.IsUrgent).ThenByDescending(r => r.CreatedAt)
            .Skip((Math.Max(1, sayfa) - 1) * 30).Take(30).ToListAsync());
    }

    [HttpGet("{id:int}")]
    public async Task<IActionResult> Details(int id)
    {
        var r = await db.ContactRequests.Include(x => x.Customer).FirstOrDefaultAsync(x => x.Id == id);
        if (r is null) return NotFound();
        // Aynı telefonla kayıtlı müşteri var mı?
        var digits = new string(r.Phone.Where(char.IsDigit).ToArray());
        var tail = digits.Length >= 10 ? digits[^10..] : digits;
        ViewData["Matches"] = tail.Length < 7 ? new List<Customer>() :
            (await db.Customers.Where(c => c.Phone != null).ToListAsync())
            .Where(c => new string(c.Phone!.Where(char.IsDigit).ToArray()).EndsWith(tail)).Take(5).ToList();
        ViewData["Title"] = $"Talep · {r.Name}";
        return View(r);
    }

    [HttpPost("{id:int}/durum")]
    public async Task<IActionResult> SetStatus(int id, RequestStatus status)
    {
        var r = await db.ContactRequests.FindAsync(id);
        if (r is null) return NotFound();
        r.Status = status;
        await db.SaveChangesAsync();
        Success($"Talep durumu: {Tr.Label(status)}");
        return BackTo($"/panel/talepler/{id}");
    }

    /// <summary>Talepten müşteri kartı açar ya da mevcut müşteriye bağlar.</summary>
    [HttpPost("{id:int}/musteri")]
    public async Task<IActionResult> ToCustomer(int id, int? customerId)
    {
        var r = await db.ContactRequests.FindAsync(id);
        if (r is null) return NotFound();
        if (customerId is int cid && await db.Customers.AnyAsync(c => c.Id == cid)) r.CustomerId = cid;
        else
        {
            var c = new Customer { Name = r.Name, Phone = r.Phone, Email = r.Email, Notes = r.Message is null ? null : $"Web talebi: {r.Message}" };
            db.Customers.Add(c);
            await db.SaveChangesAsync();
            r.CustomerId = c.Id;
        }
        if (r.Status == RequestStatus.Yeni) r.Status = RequestStatus.Arandi;
        await db.SaveChangesAsync();
        Success("Talep müşteri kartına bağlandı.");
        return Redirect($"/panel/musteriler/{r.CustomerId}");
    }

    [HttpPost("{id:int}/sil")]
    public async Task<IActionResult> Delete(int id)
    {
        var r = await db.ContactRequests.FindAsync(id);
        if (r is null) return NotFound();
        db.ContactRequests.Remove(r);
        await db.SaveChangesAsync();
        Success("Talep silindi.");
        return Redirect("/panel/talepler");
    }
}
