using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;

namespace AslanElektrik.Web.Controllers;

/// <summary>İş fotoğrafları ve personel belgeleri gibi özel dosyalar: yalnızca giriş yapmış ekip görür.</summary>
[Authorize]
public class FilesController(FileStorage storage) : Controller
{
    private static readonly FileExtensionContentTypeProvider Types = new();

    [HttpGet("/ozel/{**path}")]
    public IActionResult Get(string path)
    {
        var full = storage.PathOf(FileStorage.PrivateUrlPrefix + "/" + path);
        if (full is null || !System.IO.File.Exists(full)) return NotFound();
        if (!Types.TryGetContentType(full, out var type)) type = "application/octet-stream";
        Response.Headers.CacheControl = "private,max-age=86400";
        return PhysicalFile(full, type);
    }
}
