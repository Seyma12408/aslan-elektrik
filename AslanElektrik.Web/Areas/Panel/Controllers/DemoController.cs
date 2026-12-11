using AslanElektrik.Web.Models;
using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AslanElektrik.Web.Areas.Panel.Controllers;

/// <summary>Örnek verileri yükleme / kaldırma (yalnızca yönetici).</summary>
[Route("panel/ornek-veri"), Authorize(Roles = Roles.Yonetici)]
public class DemoController(DemoData demo) : PanelController
{
    [HttpPost("")]
    public async Task<IActionResult> Load()
    {
        var n = await demo.LoadAsync(UserId);
        Success(n > 0 ? $"Örnek veriler yüklendi ({n} kayıt)." : "Örnek veriler zaten yüklü.");
        return BackTo("/panel");
    }

    [HttpPost("kaldir")]
    public async Task<IActionResult> Remove()
    {
        var n = await demo.RemoveAsync();
        Success($"Örnek veriler kaldırıldı ({n} kayıt). Gerçek kayıtlarınıza dokunulmadı.");
        return Redirect("/panel");
    }
}
