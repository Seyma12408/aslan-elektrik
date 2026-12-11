using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Areas.Panel.Controllers;

public record TeamRow(AppUser User, string Role);

[Route("panel/ekip"), Authorize(Roles = Roles.Yonetici)]
public class TeamController(AppDbContext db, UserManager<AppUser> users) : PanelController
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var list = await db.Users.OrderByDescending(u => u.IsActive).ThenBy(u => u.FullName).ToListAsync();
        var rows = new List<TeamRow>();
        foreach (var u in list) rows.Add(new TeamRow(u, (await users.GetRolesAsync(u)).FirstOrDefault() ?? ""));
        ViewData["Title"] = "Ekip & Yetkiler";
        return View(rows);
    }

    [HttpPost("")]
    public async Task<IActionResult> Save(string? id, string userName, string fullName, string? title, string role, string color,
        bool isTechnician, string? phone, string? password, bool isActive = true)
    {
        if (!Roles.All.Contains(role)) { Error("Geçersiz rol."); return Redirect("/panel/ekip"); }
        if (string.IsNullOrWhiteSpace(fullName)) { Error("Ad soyad gerekli."); return Redirect("/panel/ekip"); }
        if (!System.Text.RegularExpressions.Regex.IsMatch(color ?? "", "^#[0-9a-fA-F]{6}$")) color = "#2563eb";

        AppUser? u;
        if (string.IsNullOrEmpty(id))
        {
            if (string.IsNullOrWhiteSpace(password)) { Error("Yeni kullanıcı için şifre gerekli."); return Redirect("/panel/ekip"); }
            u = new AppUser { UserName = (userName ?? "").Trim().ToLowerInvariant() };
            Fill(u);
            var r = await users.CreateAsync(u, password);
            if (!r.Succeeded) { Error(string.Join(" ", r.Errors.Select(e => e.Description))); return Redirect("/panel/ekip"); }
            await users.AddToRoleAsync(u, role);
            Success($"{u.FullName} eklendi. Kullanıcı adı: {u.UserName}");
            return Redirect("/panel/ekip");
        }

        u = await users.FindByIdAsync(id);
        if (u is null) return NotFound();
        var isSelf = u.Id == UserId;
        var currentRoles = await users.GetRolesAsync(u);
        if (isSelf && (role != Roles.Yonetici || !isActive)) { Error("Kendi yönetici yetkinizi kaldıramaz ya da hesabınızı pasifleştiremezsiniz."); return Redirect("/panel/ekip"); }

        Fill(u);
        var newName = (userName ?? "").Trim().ToLowerInvariant();
        if (newName.Length > 0 && newName != u.UserName)
        {
            var rn = await users.SetUserNameAsync(u, newName);
            if (!rn.Succeeded) { Error(string.Join(" ", rn.Errors.Select(e => e.Description))); return Redirect("/panel/ekip"); }
        }
        await users.UpdateAsync(u);
        if (!currentRoles.Contains(role))
        {
            await users.RemoveFromRolesAsync(u, currentRoles);
            await users.AddToRoleAsync(u, role);
        }
        if (!string.IsNullOrWhiteSpace(password))
        {
            var token = await users.GeneratePasswordResetTokenAsync(u);
            var rp = await users.ResetPasswordAsync(u, token, password);
            if (!rp.Succeeded) { Error(string.Join(" ", rp.Errors.Select(e => e.Description))); return Redirect("/panel/ekip"); }
        }
        // Rol/şifre/aktiflik değişince açık oturumlar düşsün
        await users.UpdateSecurityStampAsync(u);
        Success("Kullanıcı güncellendi.");
        return Redirect("/panel/ekip");

        void Fill(AppUser x)
        {
            x.FullName = fullName.Trim();
            x.Title = title?.Trim();
            x.Color = color!;
            x.IsTechnician = isTechnician;
            x.IsActive = isActive;
            x.PhoneNumber = phone?.Trim();
            x.LockoutEnabled = true;
        }
    }

    /// <summary>Kullanıcıyı siler; geçmişte işi/stok hareketi/ölçümü olan kullanıcı ise kayıtlar bozulmasın diye pasifleştirilir.</summary>
    [HttpPost("{id}/sil")]
    public async Task<IActionResult> Delete(string id)
    {
        var u = await users.FindByIdAsync(id);
        if (u is null) return NotFound();
        if (u.Id == UserId) { Error("Kendi hesabınızı silemezsiniz."); return Redirect("/panel/ekip"); }

        var hasHistory = await db.Jobs.AnyAsync(j => j.TechnicianId == id)
                      || await db.StockMovements.AnyAsync(m => m.UserId == id)
                      || await db.Measurements.AnyAsync(m => m.MeasuredById == id);
        if (hasHistory)
        {
            u.IsActive = false;
            await users.UpdateAsync(u);
            await users.UpdateSecurityStampAsync(u);
            await db.StockLocations.Where(l => l.AssignedUserId == id).ExecuteUpdateAsync(s => s.SetProperty(l => l.AssignedUserId, (string?)null));
            Success($"{u.FullName} geçmiş iş/stok kayıtlarında geçtiği için silinmedi, pasifleştirildi. Artık giriş yapamaz.");
            return Redirect("/panel/ekip");
        }

        var r = await users.DeleteAsync(u);
        if (!r.Succeeded) { Error(string.Join(" ", r.Errors.Select(e => e.Description))); return Redirect("/panel/ekip"); }
        Success($"{u.FullName} silindi.");
        return Redirect("/panel/ekip");
    }
}

/// <summary>Canlı saha haritası: saha uygulamasından gelen son konumlar ve bugünkü işler.</summary>
[Route("panel/harita")]
public class MapController(AppDbContext db) : PanelController
{
    [HttpGet("")]
    public async Task<IActionResult> Index()
    {
        var techs = await db.Users.Where(u => u.IsActive && u.IsTechnician).OrderBy(u => u.FullName).ToListAsync();
        var active = await db.Jobs.Include(j => j.Customer).Where(j => j.TechnicianId != null && (j.Status == JobStatus.Yolda || j.Status == JobStatus.Sahada)).ToListAsync();
        ViewData["Active"] = active;
        ViewData["Title"] = "Saha Haritası";
        return View(techs);
    }

    [HttpGet("/panel/api/harita")]
    public async Task<IActionResult> Data()
    {
        var techs = await db.Users.Where(u => u.IsActive && u.IsTechnician && u.LastLat != null).ToListAsync();
        var active = await db.Jobs.Where(j => j.TechnicianId != null && (j.Status == JobStatus.Yolda || j.Status == JobStatus.Sahada))
            .Select(j => new { j.TechnicianId, j.Id, j.No, j.Title, j.Status, j.Address }).ToListAsync();
        return Json(techs.Select(t =>
        {
            var j = active.FirstOrDefault(x => x.TechnicianId == t.Id);
            return new
            {
                name = t.DisplayName, initials = t.Initials, color = t.Color, lat = t.LastLat, lng = t.LastLng,
                seen = t.LastSeenAt is null ? "" : Tr.Ago(t.LastSeenAt.Value),
                job = j is null ? null : new { id = j.Id, title = $"{j.No} · {j.Title}", status = Tr.Label(j.Status), address = j.Address },
            };
        }));
    }
}
