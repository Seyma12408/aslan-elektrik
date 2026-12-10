using AslanElektrik.Web.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace AslanElektrik.Web.Services;

/// <summary>Panelden düzenlenen site ayarları (firma bilgisi, metinler, görseller).</summary>
public class SiteSettings(AppDbContext db, IMemoryCache cache)
{
    private const string CacheKey = "site-settings";

    public static readonly Dictionary<string, string> Defaults = new()
    {
        ["site_name"] = "Aslaneroğlu Elektrik",
        ["owner_name"] = "Ali Erkan Aslaneroğlu",
        ["tagline"] = "Ceyhan'ın güvenilir elektrikçisi",
        ["phone"] = "0533 316 33 65",
        ["whatsapp"] = "905333163365",
        ["email"] = "",
        ["address"] = "Konakoğlu, 595. Sk. 11 A, 01950 Ceyhan/Adana",
        ["hours"] = "Pazartesi – Cumartesi: 08:00 – 19:00",
        ["service_area"] = "Ceyhan ve çevresi",
        ["hero_subtitle"] = "Aslaneroğlu Elektrik'e hoş geldiniz",
        ["hero_title"] = "Eviniz ve iş yeriniz için|güvenli elektrik",
        ["hero_text"] = "Tesisattan arıza onarımına, pano montajından aydınlatmaya kadar tüm elektrik işlerinizi yönetmeliğe uygun, temiz ve zamanında yapıyoruz.",
        ["about_title"] = "Ceyhan'da elektrik işleriniz güvenli ellerde",
        ["about_text"] = "Aslaneroğlu Elektrik olarak Ceyhan ve çevresinde konut, iş yeri ve sanayi tesislerine elektrik hizmeti veriyoruz. Küçük bir priz arızasından komple bina tesisatına kadar her işe aynı özeni gösteriyoruz.\n\nİşimizi zamanında, temiz ve güvenli şekilde teslim etmeyi; kullandığımız malzemede kaliteden ödün vermemeyi ilke ediniyoruz.",
        ["about_image_1"] = "",
        ["about_image_2"] = "",
        ["why_image"] = "",
        ["years_experience"] = "",
        ["stat_projects"] = "",
        ["stat_customers"] = "",
        ["meta_description"] = "Ceyhan/Adana elektrikçi: elektrik tesisatı, arıza onarımı, pano montajı, aydınlatma, topraklama ve şarj istasyonu. Hemen arayın: 0533 316 33 65",
        ["instagram"] = "",
        ["facebook"] = "",
        ["intro_enabled"] = "1",
        ["notify_email"] = "",
        // İşletme varsayılanları (panel)
        ["labor_rate"] = "750",
        ["labor_cost_rate"] = "350",
        ["vat_rate"] = "20",
        ["quote_validity_days"] = "15",
        ["quote_payment_terms"] = "%50 iş başında, kalanı teslimde",
        ["quote_notes"] = "Fiyatlara aksi belirtilmedikçe malzeme ve işçilik dahildir. Ek işler ayrıca fiyatlandırılır.",
        ["iban"] = "",
        ["tax_info"] = "",
    };

    public async Task<Dictionary<string, string>> AllAsync()
    {
        return (await cache.GetOrCreateAsync(CacheKey, async e =>
        {
            e.AbsoluteExpirationRelativeToNow = TimeSpan.FromMinutes(10);
            var dict = new Dictionary<string, string>(Defaults);
            foreach (var s in await db.SiteSettings.AsNoTracking().ToListAsync())
                dict[s.Key] = s.Value ?? "";
            return dict;
        }))!;
    }

    public async Task SaveAsync(IDictionary<string, string?> values)
    {
        foreach (var (key, value) in values)
        {
            if (!Defaults.ContainsKey(key)) continue;
            var row = await db.SiteSettings.FindAsync(key);
            if (row is null) db.SiteSettings.Add(new() { Key = key, Value = value?.Trim() });
            else row.Value = value?.Trim();
        }
        await db.SaveChangesAsync();
        cache.Remove(CacheKey);
    }
}

public static class SettingsExtensions
{
    public static string Get(this Dictionary<string, string> s, string key) => s.TryGetValue(key, out var v) ? v : "";
}
