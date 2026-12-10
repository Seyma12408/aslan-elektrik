using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Areas.Panel.Controllers;

public record ChartPoint(string Label, string Long, decimal Value, bool Current = false);
public record AlertItem(string Kind, string Icon, string Text, string? Sub, string? Href);
public record TeamMember(AppUser User, Job? Active, Job? Next, int TodayCount, int TodayDone);

public class DashboardVm
{
    public List<Job> TodayJobs { get; set; } = [];
    public int TodayDone { get; set; }
    public decimal MonthRevenue { get; set; }
    public decimal LastMonthRevenue { get; set; }
    public int PendingQuotes { get; set; }
    public decimal PendingQuotesTotal { get; set; }
    public int OpenUrgent { get; set; }
    public int Unassigned { get; set; }
    public decimal Receivable { get; set; }
    public List<ChartPoint> Revenue { get; set; } = [];
    public List<TeamMember> Team { get; set; } = [];
    public List<AlertItem> Alerts { get; set; } = [];
    public List<ContactRequest> Requests { get; set; } = [];
}

[Route("panel")]
public class DashboardController(AppDbContext db) : PanelController
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var today = Tr.Today;
        var dayStart = Tr.DayStartUtc(today);
        var dayEnd = Tr.DayStartUtc(today.AddDays(1));
        var monthStart = new DateOnly(today.Year, today.Month, 1);
        var sixStart = monthStart.AddMonths(-5);
        var sixStartUtc = Tr.DayStartUtc(sixStart);

        var vm = new DashboardVm();

        vm.TodayJobs = await db.Jobs.Include(j => j.Customer).Include(j => j.Technician)
            .Where(j => j.ScheduledStart >= dayStart && j.ScheduledStart < dayEnd && j.Status != JobStatus.Iptal)
            .OrderBy(j => j.ScheduledStart).ToListAsync();
        vm.TodayDone = vm.TodayJobs.Count(j => j.Status == JobStatus.Tamamlandi);

        // Ciro: tamamlanan işlerin KDV hariç tutarı
        var done = await db.Jobs.Include(j => j.Materials)
            .Where(j => j.Status == JobStatus.Tamamlandi && j.CompletedAt >= sixStartUtc).AsSplitQuery().ToListAsync();
        for (var i = 0; i < 6; i++)
        {
            var m = sixStart.AddMonths(i);
            var from = Tr.DayStartUtc(m);
            var to = Tr.DayStartUtc(m.AddMonths(1));
            var sum = done.Where(j => j.CompletedAt >= from && j.CompletedAt < to).Sum(j => j.SubTotal);
            vm.Revenue.Add(new ChartPoint(m.ToString("MMM", Tr.Culture), m.ToString("MMMM yyyy", Tr.Culture), sum, i == 5));
        }
        vm.MonthRevenue = vm.Revenue[^1].Value;
        vm.LastMonthRevenue = vm.Revenue[^2].Value;

        var pending = await db.Quotes.Include(q => q.Items).Where(q => q.Status == QuoteStatus.Gonderildi && !q.IsTemplate).ToListAsync();
        vm.PendingQuotes = pending.Count;
        vm.PendingQuotesTotal = pending.Sum(q => q.GrandTotal);

        vm.OpenUrgent = await db.Jobs.CountAsync(j => j.Priority == JobPriority.Acil && j.Status != JobStatus.Tamamlandi && j.Status != JobStatus.Iptal);
        vm.Unassigned = await db.Jobs.CountAsync(j => j.Status == JobStatus.Bekliyor);

        var unpaid = await db.Jobs.Include(j => j.Materials).Where(j => j.Status == JobStatus.Tamamlandi).AsSplitQuery().ToListAsync();
        vm.Receivable = unpaid.Sum(j => Math.Max(0, j.GrandTotal - j.PaidAmount));

        // Ekip durumu
        var techs = await db.Users.Where(u => u.IsActive && u.IsTechnician).OrderBy(u => u.FullName).ToListAsync();
        var activeJobs = await db.Jobs.Include(j => j.Customer)
            .Where(j => j.TechnicianId != null && (j.Status == JobStatus.Yolda || j.Status == JobStatus.Sahada)).ToListAsync();
        foreach (var t in techs)
        {
            var mine = vm.TodayJobs.Where(j => j.TechnicianId == t.Id).ToList();
            vm.Team.Add(new TeamMember(t,
                activeJobs.FirstOrDefault(j => j.TechnicianId == t.Id),
                mine.FirstOrDefault(j => j.Status == JobStatus.Planlandi && j.ScheduledStart >= DateTime.UtcNow.AddMinutes(-30)),
                mine.Count, mine.Count(j => j.Status == JobStatus.Tamamlandi)));
        }

        vm.Alerts = await BuildAlertsAsync(today);
        vm.Requests = await db.ContactRequests.Where(r => r.Status == RequestStatus.Yeni)
            .OrderByDescending(r => r.IsUrgent).ThenByDescending(r => r.CreatedAt).Take(6).ToListAsync();

        ViewData["Title"] = "Genel Bakış";
        return View(vm);
    }

    private async Task<List<AlertItem>> BuildAlertsAsync(DateOnly today)
    {
        var soon = today.AddDays(30);
        var list = new List<AlertItem>();

        var products = await db.Products.Include(p => p.Levels).Where(p => p.IsActive && p.MinStock > 0).ToListAsync();
        var critical = products.Where(p => p.TotalStock <= p.MinStock).ToList();
        if (critical.Count > 0)
            list.Add(new AlertItem("red", "fas fa-box-open", $"{critical.Count} ürün kritik stok seviyesinde",
                string.Join(", ", critical.Take(3).Select(p => p.Name)) + (critical.Count > 3 ? "…" : ""), "/panel/stok/siparis"));

        var docs = await db.StaffDocuments.Include(d => d.User).Where(d => d.ExpiresAt != null && d.ExpiresAt <= soon).OrderBy(d => d.ExpiresAt).ToListAsync();
        foreach (var d in docs.Take(4))
        {
            var expired = d.ExpiresAt < today;
            list.Add(new AlertItem(expired ? "red" : "amber", "fas fa-id-badge",
                $"{d.User?.DisplayName}: {d.Name} {(expired ? "süresi doldu" : "süresi doluyor")}", Tr.Date(d.ExpiresAt), "/panel/uyum/belgeler"));
        }

        var meas = await db.Measurements.Include(m => m.Customer)
            .Where(m => m.NextDue != null && m.NextDue <= soon && m.NextDue >= today.AddDays(-60)).OrderBy(m => m.NextDue).ToListAsync();
        // aynı müşteri + tür için yalnızca son ölçüm
        var latest = await db.Measurements.GroupBy(m => new { m.CustomerId, m.Type }).Select(g => g.Max(x => x.Id)).ToListAsync();
        foreach (var m in meas.Where(m => latest.Contains(m.Id)).Take(4))
            list.Add(new AlertItem("blue", "fas fa-tachometer-alt", $"{m.Customer?.Name ?? "Müşterisiz"}: periyodik {Tr.Label(m.Type).ToLower(Tr.Culture)} ölçümü",
                Tr.Date(m.NextDue), m.CustomerId != null ? $"/panel/musteriler/{m.CustomerId}" : "/panel/uyum"));

        var eq = await db.CustomerEquipment.Include(e => e.Customer).Where(e => e.NextMaintenance != null && e.NextMaintenance <= soon).OrderBy(e => e.NextMaintenance).Take(4).ToListAsync();
        foreach (var e in eq)
            list.Add(new AlertItem("blue", "fas fa-tools", $"{e.Customer?.Name}: {e.Name} bakımı", Tr.Date(e.NextMaintenance), $"/panel/musteriler/{e.CustomerId}"));

        var contracts = await db.Customers.Where(c => c.ContractRenewal != null && c.ContractRenewal <= soon).OrderBy(c => c.ContractRenewal).Take(4).ToListAsync();
        foreach (var c in contracts)
            list.Add(new AlertItem("amber", "fas fa-file-signature", $"{c.Name}: bakım sözleşmesi yenileme", Tr.Date(c.ContractRenewal), $"/panel/musteriler/{c.Id}"));

        return list;
    }

    /// <summary>Genel arama: iş, müşteri, ürün, teklif.</summary>
    [HttpGet("ara")]
    public async Task<IActionResult> Search(string? q)
    {
        q = (q ?? "").Trim();
        ViewData["Title"] = "Arama";
        ViewData["Q"] = q;
        if (q.Length < 2) return View(new SearchVm());
        var like = $"%{q}%";
        var digits = new string(q.Where(char.IsDigit).ToArray());
        var vm = new SearchVm
        {
            Jobs = await db.Jobs.Include(j => j.Customer).Where(j => EF.Functions.ILike(j.No, like) || EF.Functions.ILike(j.Title, like)
                || (j.Address != null && EF.Functions.ILike(j.Address, like)) || (j.Customer != null && EF.Functions.ILike(j.Customer.Name, like)))
                .OrderByDescending(j => j.Id).Take(15).ToListAsync(),
            Customers = await db.Customers.Where(c => EF.Functions.ILike(c.Name, like) || (c.Phone != null && digits.Length >= 4 && c.Phone.Replace(" ", "").Contains(digits))
                || (c.Address != null && EF.Functions.ILike(c.Address, like))).OrderBy(c => c.Name).Take(15).ToListAsync(),
            Products = await db.Products.Include(p => p.Levels).Where(p => p.Barcode == q || EF.Functions.ILike(p.Name, like) || (p.Brand != null && EF.Functions.ILike(p.Brand, like)))
                .OrderBy(p => p.Name).Take(15).ToListAsync(),
            Quotes = await db.Quotes.Include(x => x.Customer).Where(x => !x.IsTemplate && (EF.Functions.ILike(x.No, like) || EF.Functions.ILike(x.Title, like)
                || (x.CustomerName != null && EF.Functions.ILike(x.CustomerName, like)))).OrderByDescending(x => x.Id).Take(10).ToListAsync(),
        };
        // Tek bir tam eşleşme varsa doğrudan git
        if (vm.Total == 1)
        {
            if (vm.Jobs.Count == 1) return Redirect($"/panel/isler/{vm.Jobs[0].Id}");
            if (vm.Customers.Count == 1) return Redirect($"/panel/musteriler/{vm.Customers[0].Id}");
            if (vm.Products.Count == 1) return Redirect($"/panel/stok/urun/{vm.Products[0].Id}");
            if (vm.Quotes.Count == 1) return Redirect($"/panel/teklifler/{vm.Quotes[0].Id}");
        }
        return View(vm);
    }
}

public class SearchVm
{
    public List<Job> Jobs { get; set; } = [];
    public List<Customer> Customers { get; set; } = [];
    public List<Product> Products { get; set; } = [];
    public List<Quote> Quotes { get; set; } = [];
    public int Total => Jobs.Count + Customers.Count + Products.Count + Quotes.Count;
}
