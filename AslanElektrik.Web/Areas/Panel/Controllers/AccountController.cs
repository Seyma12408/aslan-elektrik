using AslanElektrik.Web.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;

namespace AslanElektrik.Web.Areas.Panel.Controllers;

[Area("Panel")]
public class AccountController(SignInManager<AppUser> signIn, UserManager<AppUser> users) : Controller
{
    [AllowAnonymous, HttpGet("/panel/giris")]
    public IActionResult Login(string? returnUrl)
    {
        if (User.Identity?.IsAuthenticated == true) return Redirect(SafeReturn(returnUrl));
        ViewData["ReturnUrl"] = returnUrl;
        return View();
    }

    [AllowAnonymous, HttpPost("/panel/giris"), EnableRateLimiting("login")]
    public async Task<IActionResult> Login(string username, string password, bool remember, string? returnUrl)
    {
        ViewData["ReturnUrl"] = returnUrl;
        username = (username ?? "").Trim().ToLowerInvariant();
        var user = await users.FindByNameAsync(username);
        if (user is null || !user.IsActive)
        {
            ViewData["Error"] = "Kullanıcı adı veya şifre hatalı.";
            return View();
        }
        var result = await signIn.PasswordSignInAsync(user, password ?? "", remember, lockoutOnFailure: true);
        if (result.IsLockedOut) { ViewData["Error"] = "Çok fazla hatalı deneme. 15 dakika sonra tekrar deneyin."; return View(); }
        if (!result.Succeeded) { ViewData["Error"] = "Kullanıcı adı veya şifre hatalı."; return View(); }

        // Teknisyen paneli değil saha uygulamasını kullanır
        var roles = await users.GetRolesAsync(user);
        if (!roles.Contains(Roles.Yonetici) && !roles.Contains(Roles.Ofis)) return Redirect("/depo");
        return Redirect(SafeReturn(returnUrl));
    }

    [HttpPost("/panel/cikis")]
    public async Task<IActionResult> Logout()
    {
        await signIn.SignOutAsync();
        return Redirect("/panel/giris");
    }

    [Authorize, HttpGet("/panel/profil")]
    public async Task<IActionResult> Profile() => View(await users.GetUserAsync(User));

    [Authorize, HttpPost("/panel/profil")]
    public async Task<IActionResult> Profile(string currentPassword, string newPassword, string newPassword2)
    {
        var user = await users.GetUserAsync(User);
        if (user is null) return Challenge();
        if (newPassword != newPassword2) { TempData["Error"] = "Yeni şifreler aynı değil."; return Redirect("/panel/profil"); }
        var r = await users.ChangePasswordAsync(user, currentPassword ?? "", newPassword ?? "");
        if (!r.Succeeded) { TempData["Error"] = string.Join(" ", r.Errors.Select(e => e.Description)); return Redirect("/panel/profil"); }
        await signIn.RefreshSignInAsync(user);
        TempData["Success"] = "Şifreniz değiştirildi.";
        return Redirect("/panel/profil");
    }

    private string SafeReturn(string? url) => !string.IsNullOrEmpty(url) && Url.IsLocalUrl(url) ? url : "/panel";
}
