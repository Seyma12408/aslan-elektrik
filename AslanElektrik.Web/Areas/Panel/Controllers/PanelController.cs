using System.Security.Claims;
using AslanElektrik.Web.Models;
using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AslanElektrik.Web.Areas.Panel.Controllers;

/// <summary>Panel denetleyicilerinin tabanı: yalnızca yönetici ve ofis rolleri.</summary>
[Area("Panel"), Authorize(Roles = Roles.PanelRoles)]
public abstract class PanelController : Controller
{
    protected string? UserId => User.FindFirstValue(ClaimTypes.NameIdentifier);
    protected bool IsAdmin => User.IsInRole(Roles.Yonetici);
    protected void Success(string message) => TempData["Success"] = message;
    protected void Error(string message) => TempData["Error"] = message;

    /// <summary>datetime-local alanı (İstanbul saati) → UTC</summary>
    protected static DateTime? LocalToUtc(DateTime? local) => local is null ? null : Tr.ToUtc(local.Value);

    protected IActionResult BackTo(string fallback)
    {
        var r = Request.Headers.Referer.ToString();
        return Url.IsLocalUrl(r) || (Uri.TryCreate(r, UriKind.Absolute, out var u) && u.Host == Request.Host.Host)
            ? Redirect(r) : Redirect(fallback);
    }
}
