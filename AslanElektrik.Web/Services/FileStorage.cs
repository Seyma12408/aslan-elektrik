namespace AslanElektrik.Web.Services;

/// <summary>Yüklenen görseller: içerik türü ve dosya imzası kontrol edilir, rastgele adla saklanır.</summary>
public class FileStorage(IConfiguration config, IWebHostEnvironment env)
{
    public string Root { get; } = Path.GetFullPath(config["Storage:UploadPath"] ?? Path.Combine(env.ContentRootPath, "App_Data", "uploads"));
    public const string UrlPrefix = "/uploads";
    /// <summary>"ozel/..." klasörleri herkese açık sunulmaz; yalnızca giriş yapmış kullanıcılara /ozel/... üzerinden verilir.</summary>
    public const string PrivateFolder = "ozel";
    public const string PrivateUrlPrefix = "/ozel";

    private static string ToUrl(string folder, string name) =>
        folder.StartsWith(PrivateFolder + "/") ? $"{PrivateUrlPrefix}/{folder[(PrivateFolder.Length + 1)..]}/{name}" : $"{UrlPrefix}/{folder}/{name}";

    /// <summary>URL → diskteki tam yol (kök dışına çıkışa izin vermez).</summary>
    public string? PathOf(string? url)
    {
        if (string.IsNullOrEmpty(url)) return null;
        string rel;
        if (url.StartsWith(UrlPrefix + "/")) rel = url[(UrlPrefix.Length + 1)..];
        else if (url.StartsWith(PrivateUrlPrefix + "/")) rel = PrivateFolder + "/" + url[(PrivateUrlPrefix.Length + 1)..];
        else return null;
        var full = Path.GetFullPath(Path.Combine(Root, rel));
        return full.StartsWith(Root + Path.DirectorySeparatorChar) ? full : null;
    }
    private const long MaxBytes = 10 * 1024 * 1024;

    private static readonly Dictionary<string, (string Ext, byte[][] Magic)> Allowed = new()
    {
        ["image/jpeg"] = (".jpg", [[0xFF, 0xD8, 0xFF]]),
        ["image/png"] = (".png", [[0x89, 0x50, 0x4E, 0x47]]),
        ["image/webp"] = (".webp", [[0x52, 0x49, 0x46, 0x46]]),
        ["image/gif"] = (".gif", [[0x47, 0x49, 0x46, 0x38]]),
    };

    /// <returns>"/uploads/klasor/xxxx.jpg" ya da geçersizse null</returns>
    public async Task<string?> SaveImageAsync(IFormFile? file, string folder)
    {
        if (file is null || file.Length == 0 || file.Length > MaxBytes) return null;
        if (!Allowed.TryGetValue(file.ContentType.ToLowerInvariant(), out var spec)) return null;

        await using var input = file.OpenReadStream();
        var head = new byte[8];
        var read = await input.ReadAsync(head);
        if (!spec.Magic.Any(m => read >= m.Length && head.AsSpan(0, m.Length).SequenceEqual(m))) return null;
        input.Position = 0;

        var dir = Path.Combine(Root, folder);
        Directory.CreateDirectory(dir);
        var name = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(10)).ToLowerInvariant() + spec.Ext;
        await using (var output = File.Create(Path.Combine(dir, name)))
            await input.CopyToAsync(output);
        return ToUrl(folder, name);
    }

    /// <summary>Belge: görsel veya PDF.</summary>
    public async Task<string?> SaveDocumentAsync(IFormFile? file, string folder)
    {
        if (file is null || file.Length == 0 || file.Length > MaxBytes) return null;
        if (file.ContentType.Equals("application/pdf", StringComparison.OrdinalIgnoreCase))
        {
            await using var input = file.OpenReadStream();
            var head = new byte[4];
            if (await input.ReadAsync(head) < 4 || !head.AsSpan().SequenceEqual("%PDF"u8)) return null;
            input.Position = 0;
            var dir = Path.Combine(Root, folder);
            Directory.CreateDirectory(dir);
            var name = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(10)).ToLowerInvariant() + ".pdf";
            await using (var output = File.Create(Path.Combine(dir, name)))
                await input.CopyToAsync(output);
            return ToUrl(folder, name);
        }
        return await SaveImageAsync(file, folder);
    }

    public void Delete(string? url)
    {
        var full = PathOf(url);
        if (full is not null && File.Exists(full)) File.Delete(full);
    }
}
