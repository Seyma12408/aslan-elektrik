using AslanElektrik.Web.Models;
using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Data;

public static class Seed
{
    /// <summary>Her yeni iş emrine eklenen kontrol listesi. Güvenlik adımları atlanamaz.</summary>
    public static readonly (string Text, bool Safety)[] DefaultChecklist =
    [
        ("Enerji kesildi, kilitleme–etiketleme yapıldı", true),
        ("Gerilim yokluğu ölçü aletiyle kontrol edildi", true),
        ("Kişisel koruyucu donanım (KKD) kullanıldı", true),
        ("İş öncesi fotoğraf çekildi", false),
        ("Yapılan devreler etiketlendi", false),
        ("Topraklama / kaçak akım testi yapıldı", false),
        ("İş sonrası fotoğraf çekildi, alan temizlendi", false),
        ("Müşteri bilgilendirildi ve imza alındı", false),
    ];

    public static async Task RunAsync(IServiceProvider sp)
    {
        var db = sp.GetRequiredService<AppDbContext>();
        var config = sp.GetRequiredService<IConfiguration>();
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("Seed");

        await db.Database.MigrateAsync();

        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var r in Roles.All)
            if (!await roles.RoleExistsAsync(r)) await roles.CreateAsync(new IdentityRole(r));

        var users = sp.GetRequiredService<UserManager<AppUser>>();
        if (!await users.Users.AnyAsync())
        {
            var password = config["Seed:AdminPassword"];
            var generated = string.IsNullOrWhiteSpace(password);
            if (generated) password = "Ae!" + Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(9)).Replace('/', 'x').Replace('+', 'y');
            var admin = new AppUser
            {
                UserName = "admin",
                FullName = "Ali Erkan Aslaneroğlu",
                Title = "Firma sahibi",
                Color = "#f5b400",
                IsTechnician = true,
                EmailConfirmed = true,
            };
            var res = await users.CreateAsync(admin, password!);
            if (!res.Succeeded) throw new Exception("Yönetici oluşturulamadı: " + string.Join(", ", res.Errors.Select(e => e.Description)));
            await users.AddToRoleAsync(admin, Roles.Yonetici);
            log.LogWarning("İlk yönetici oluşturuldu → kullanıcı adı: admin  şifre: {Password}{Note}", generated ? password : "(Seed:AdminPassword)",
                generated ? "  — giriş yaptıktan sonra değiştirin" : "");
        }

        if (!await db.StockLocations.AnyAsync())
        {
            db.StockLocations.Add(new StockLocation { Name = "Merkez Depo", Kind = LocationKind.Depo });
            await db.SaveChangesAsync();
        }

        if (!await db.SiteServices.AnyAsync())
        {
            (string Title, string Icon, string Summary)[] services =
            [
                ("Elektrik Tesisatı", "icon-socket", "Yeni bina, tadilat ve yenileme için komple iç tesisat; priz, anahtar ve hat çekimi."),
                ("Arıza Tespit ve Onarım", "icon-settings", "Sigorta atması, kaçak, kısa devre ve elektrik kesintisinde hızlı müdahale."),
                ("Pano Montajı ve Bakımı", "fas fa-th-large", "Sigorta kutusu ve dağıtım panosu kurulumu, yenilenmesi, kaçak akım rölesi montajı."),
                ("Aydınlatma Sistemleri", "icon-ceiling-lamp", "İç ve dış mekân, LED, spot, avize ve bahçe aydınlatması kurulumu."),
                ("Topraklama ve Kaçak Akım", "fas fa-shield-alt", "Can ve mal güvenliği için topraklama tesisatı, ölçüm ve raporlama."),
                ("Elektrikli Araç Şarj İstasyonu", "icon-chirger", "Ev ve iş yeri için duvar tipi şarj ünitesi montajı ve hat çekimi."),
                ("Zayıf Akım ve Kamera", "fas fa-video", "Güvenlik kamerası, diyafon, internet ve TV hatlarının çekilmesi."),
                ("Ölçüm ve Raporlama", "icon-certified", "Topraklama, izolasyon ve kaçak akım ölçümleri; periyodik kontrol raporu."),
            ];
            var i = 0;
            foreach (var (title, icon, summary) in services)
                db.SiteServices.Add(new SiteService { Title = title, Slug = Tr.Slugify(title), Icon = icon, Summary = summary, Body = summary, Sort = i++ });
            await db.SaveChangesAsync();
        }

        // Paneli denemek için örnek veriler: yalnızca ilk kurulumda bir kez (sonra panelden kaldırılabilir)
        if (config.GetValue("Seed:DemoData", true))
        {
            var adminId = (await users.GetUsersInRoleAsync(Roles.Yonetici)).OrderBy(u => u.CreatedAt).Select(u => u.Id).FirstOrDefault();
            await sp.GetRequiredService<DemoData>().SeedOnceAsync(adminId, log);
        }
    }
}
