using System.Text;
using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Areas.Panel.Controllers;

public record TypeRow(JobType Type, int Count, decimal Revenue, decimal Profit);
public record TechRow(AppUser User, int Done, decimal Hours, decimal Revenue, double AvgMinutes);
public record MaterialRow(string Name, string Unit, decimal Qty, decimal Revenue);

public class ReportVm
{
    public DateOnly From { get; set; }
    public DateOnly To { get; set; }
    public List<Job> Jobs { get; set; } = [];
    public decimal Revenue { get; set; }
    public decimal Cost { get; set; }
    public decimal Collected { get; set; }
    public List<ChartPoint> Monthly { get; set; } = [];
    public List<TypeRow> ByType { get; set; } = [];
    public List<TechRow> ByTech { get; set; } = [];
    public List<MaterialRow> Materials { get; set; } = [];
    public List<(Customer Customer, decimal Revenue, int Jobs)> TopCustomers { get; set; } = [];
    public int QuotesTotal { get; set; }
    public int QuotesWon { get; set; }
    public int Requests { get; set; }
}

[Route("panel/raporlar")]
public class ReportsController(AppDbContext db) : PanelController
{
    private async Task<ReportVm> BuildAsync(DateOnly? bas, DateOnly? bit)
    {
        var today = Tr.Today;
        var from = bas ?? new DateOnly(today.Year, today.Month, 1);
        var to = bit ?? today;
        if (to < from) (from, to) = (to, from);
        var f = Tr.DayStartUtc(from);
        var t = Tr.DayStartUtc(to.AddDays(1));

        var vm = new ReportVm { From = from, To = to };
        vm.Jobs = await db.Jobs.Include(j => j.Materials).Include(j => j.Customer).Include(j => j.Technician)
            .Where(j => j.Status == JobStatus.Tamamlandi && j.CompletedAt >= f && j.CompletedAt < t)
            .OrderBy(j => j.CompletedAt).AsSplitQuery().ToListAsync();
        vm.Revenue = vm.Jobs.Sum(j => j.SubTotal);
        vm.Cost = vm.Jobs.Sum(j => j.Cost);
        vm.Collected = vm.Jobs.Sum(j => j.PaidAmount);

        vm.ByType = vm.Jobs.GroupBy(j => j.Type).Select(g => new TypeRow(g.Key, g.Count(), g.Sum(j => j.SubTotal), g.Sum(j => j.SubTotal - j.Cost)))
            .OrderByDescending(r => r.Revenue).ToList();
        vm.ByTech = vm.Jobs.Where(j => j.Technician != null).GroupBy(j => j.TechnicianId).Select(g => new TechRow(g.First().Technician!, g.Count(), g.Sum(j => j.LaborHours),
                g.Sum(j => j.SubTotal), g.Where(j => j.StartedAt != null).Select(j => (j.CompletedAt!.Value - j.StartedAt!.Value).TotalMinutes).DefaultIfEmpty(0).Average()))
            .OrderByDescending(r => r.Revenue).ToList();
        vm.Materials = vm.Jobs.SelectMany(j => j.Materials).GroupBy(m => (m.Name, m.Unit))
            .Select(g => new MaterialRow(g.Key.Name, g.Key.Unit, g.Sum(m => m.Qty), g.Sum(m => m.Qty * m.UnitPrice))).OrderByDescending(m => m.Revenue).Take(10).ToList();
        vm.TopCustomers = vm.Jobs.Where(j => j.Customer != null).GroupBy(j => j.CustomerId)
            .Select(g => (g.First().Customer!, g.Sum(j => j.SubTotal), g.Count())).OrderByDescending(x => x.Item2).Take(8).ToList();

        vm.QuotesTotal = await db.Quotes.CountAsync(q => !q.IsTemplate && q.CreatedAt >= f && q.CreatedAt < t && q.Status != QuoteStatus.Taslak);
        vm.QuotesWon = await db.Quotes.CountAsync(q => !q.IsTemplate && q.CreatedAt >= f && q.CreatedAt < t && (q.Status == QuoteStatus.Kabul || q.Status == QuoteStatus.IseDonustu));
        vm.Requests = await db.ContactRequests.CountAsync(r => r.CreatedAt >= f && r.CreatedAt < t);

        // Son 12 ay
        var start = new DateOnly(today.Year, today.Month, 1).AddMonths(-11);
        var sUtc = Tr.DayStartUtc(start);
        var year = await db.Jobs.Include(j => j.Materials).Where(j => j.Status == JobStatus.Tamamlandi && j.CompletedAt >= sUtc).AsSplitQuery().ToListAsync();
        for (var i = 0; i < 12; i++)
        {
            var m = start.AddMonths(i);
            var a = Tr.DayStartUtc(m); var b = Tr.DayStartUtc(m.AddMonths(1));
            vm.Monthly.Add(new ChartPoint(m.ToString("MMM", Tr.Culture), m.ToString("MMMM yyyy", Tr.Culture),
                year.Where(j => j.CompletedAt >= a && j.CompletedAt < b).Sum(j => j.SubTotal), i == 11));
        }
        return vm;
    }

    [HttpGet("")]
    public async Task<IActionResult> Index(DateOnly? bas, DateOnly? bit)
    {
        ViewData["Title"] = "Raporlar";
        return View(await BuildAsync(bas, bit));
    }

    [HttpGet("isler.csv")]
    public async Task<IActionResult> Csv(DateOnly? bas, DateOnly? bit)
    {
        var vm = await BuildAsync(bas, bit);
        var sb = new StringBuilder("İş No;Tamamlanma;İş;Tür;Müşteri;Teknisyen;Malzeme;İşçilik;Ara Toplam;KDV;Genel Toplam;Tahsil Edilen;Maliyet;Kâr\n");
        foreach (var j in vm.Jobs)
            sb.AppendLine(string.Join(";", new[] { j.No, Tr.Date(j.CompletedAt), j.Title, Tr.Label(j.Type), j.Customer?.Name, j.Technician?.DisplayName,
                Tr.Num(j.MaterialTotal), Tr.Num(j.LaborTotal), Tr.Num(j.SubTotal), Tr.Num(j.VatAmount), Tr.Num(j.GrandTotal), Tr.Num(j.PaidAmount),
                Tr.Num(j.Cost), Tr.Num(j.SubTotal - j.Cost) }.Select(CustomersController.Csv)));
        return File(Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray(), "text/csv", $"isler-{vm.From:yyyyMMdd}-{vm.To:yyyyMMdd}.csv");
    }
}
