using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Areas.Panel.Controllers;

public class CalendarVm
{
    public DateOnly Day { get; set; }
    public int StartHour { get; set; } = 7;
    public int EndHour { get; set; } = 20;
    public List<AppUser> Technicians { get; set; } = [];
    public List<Job> Jobs { get; set; } = [];
    public List<Job> Pool { get; set; } = [];
}

public record MoveJobRequest(int Id, string? TechnicianId, string? Start, int? Duration);

[Route("panel/takvim")]
public class CalendarController(AppDbContext db) : PanelController
{
    [HttpGet("")]
    public async Task<IActionResult> Index(DateOnly? gun)
    {
        var day = gun ?? Tr.Today;
        var from = Tr.DayStartUtc(day);
        var to = Tr.DayStartUtc(day.AddDays(1));
        var vm = new CalendarVm
        {
            Day = day,
            Technicians = await db.Users.Where(u => u.IsActive && u.IsTechnician).OrderBy(u => u.FullName).ToListAsync(),
            Jobs = await db.Jobs.Include(j => j.Customer)
                .Where(j => j.ScheduledStart >= from && j.ScheduledStart < to && j.Status != JobStatus.Iptal && j.TechnicianId != null)
                .ToListAsync(),
            // Havuz: teknisyeni ya da zamanı olmayan açık işler
            Pool = await db.Jobs.Include(j => j.Customer)
                .Where(j => (j.TechnicianId == null || j.ScheduledStart == null) && j.Status != JobStatus.Iptal && j.Status != JobStatus.Tamamlandi)
                .OrderByDescending(j => j.Priority).ThenBy(j => j.CreatedAt).Take(60).ToListAsync(),
        };
        // Saat aralığını işlere göre genişlet
        foreach (var j in vm.Jobs)
        {
            var s = Tr.ToLocal(j.ScheduledStart!.Value);
            var e = s.AddMinutes(j.DurationMinutes);
            vm.StartHour = Math.Min(vm.StartHour, s.Hour);
            vm.EndHour = Math.Max(vm.EndHour, Math.Min(24, e.Hour + (e.Minute > 0 ? 1 : 0)));
        }
        ViewData["Title"] = "Takvim & Sevkiyat";
        return View(vm);
    }

    /// <summary>Sürükle-bırak: işi teknisyene/saate taşır ya da havuza geri alır.</summary>
    [HttpPost("/panel/api/takvim/tasi")]
    public async Task<IActionResult> Move([FromBody] MoveJobRequest req)
    {
        var job = await db.Jobs.FindAsync(req.Id);
        if (job is null) return NotFound(new { error = "İş bulunamadı." });
        if (job.Status is JobStatus.Tamamlandi or JobStatus.Iptal) return BadRequest(new { error = "Kapanmış iş taşınamaz." });

        if (string.IsNullOrEmpty(req.TechnicianId))
        {
            job.TechnicianId = null;
            job.ScheduledStart = null;
            if (job.Status == JobStatus.Planlandi) job.Status = JobStatus.Bekliyor;
        }
        else
        {
            if (!await db.Users.AnyAsync(u => u.Id == req.TechnicianId && u.IsActive))
                return BadRequest(new { error = "Teknisyen bulunamadı." });
            if (!System.DateTime.TryParse(req.Start, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var local))
                return BadRequest(new { error = "Geçersiz saat." });
            job.TechnicianId = req.TechnicianId;
            job.ScheduledStart = Tr.ToUtc(local);
            if (req.Duration is >= 15 and <= 24 * 60) job.DurationMinutes = req.Duration.Value;
            if (job.Status == JobStatus.Bekliyor) job.Status = JobStatus.Planlandi;
        }
        await db.SaveChangesAsync();

        // Aynı teknisyende çakışma uyarısı
        string? warning = null;
        if (job.TechnicianId != null && job.ScheduledStart != null)
        {
            var start = job.ScheduledStart.Value;
            var end = start.AddMinutes(job.DurationMinutes);
            var clash = await db.Jobs.Where(j => j.Id != job.Id && j.TechnicianId == job.TechnicianId && j.Status != JobStatus.Iptal
                    && j.ScheduledStart < end && j.ScheduledStart!.Value.AddMinutes(j.DurationMinutes) > start)
                .Select(j => j.No + " " + j.Title).FirstOrDefaultAsync();
            if (clash != null) warning = $"Çakışma: {clash}";
        }
        return Ok(new { ok = true, status = Tr.Label(job.Status), warning });
    }
}
