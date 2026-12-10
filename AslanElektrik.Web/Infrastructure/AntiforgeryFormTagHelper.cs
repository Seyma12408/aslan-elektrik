using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc.Rendering;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Razor.TagHelpers;

namespace AslanElektrik.Web.Infrastructure;

/// <summary>
/// action'ı elle yazılmış POST formlarına da CSRF belirtecini ekler (yerleşik FormTagHelper bunu yapmaz).
/// </summary>
[HtmlTargetElement("form", Attributes = "method")]
public class AntiforgeryFormTagHelper(IAntiforgery antiforgery) : TagHelper
{
    public override int Order => 1000;

    [HtmlAttributeNotBound, ViewContext]
    public ViewContext ViewContext { get; set; } = default!;

    public override async Task ProcessAsync(TagHelperContext context, TagHelperOutput output)
    {
        var method = output.Attributes["method"]?.Value?.ToString();
        if (!string.Equals(method, "post", StringComparison.OrdinalIgnoreCase)) return;
        var content = await output.GetChildContentAsync();
        if (content.GetContent().Contains("__RequestVerificationToken") || output.PostContent.GetContent().Contains("__RequestVerificationToken")) return;
        var tokens = antiforgery.GetAndStoreTokens(ViewContext.HttpContext);
        output.PostContent.AppendHtml($"<input name=\"{tokens.FormFieldName}\" type=\"hidden\" value=\"{tokens.RequestToken}\" />");
    }
}
