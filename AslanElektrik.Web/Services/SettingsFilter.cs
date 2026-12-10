using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace AslanElektrik.Web.Services;

/// <summary>Her görünüme site ayarlarını ViewData["Settings"] olarak koyar.</summary>
public class SettingsFilter(SiteSettings settings) : IAsyncResultFilter
{
    public async Task OnResultExecutionAsync(ResultExecutingContext context, ResultExecutionDelegate next)
    {
        if (context.Result is ViewResult or PartialViewResult && context.Controller is Controller c)
            c.ViewData["Settings"] = await settings.AllAsync();
        await next();
    }
}

public static class HtmlSettingsExtensions
{
    public static Dictionary<string, string> Settings(this IHtmlHelper html) =>
        html.ViewData["Settings"] as Dictionary<string, string> ?? new(SiteSettings.Defaults);
}
