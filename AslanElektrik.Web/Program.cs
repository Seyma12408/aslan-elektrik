using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using AslanElektrik.Web.Services;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.FileProviders;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;

var connectionString = config.GetConnectionString("Default")
    ?? throw new InvalidOperationException("ConnectionStrings:Default tanımlı değil (appsettings veya ortam değişkeni).");

builder.Services.AddDbContext<AppDbContext>(o => o.UseNpgsql(connectionString));

builder.Services.AddIdentity<AppUser, IdentityRole>(o =>
    {
        o.Password.RequiredLength = 8;
        o.Password.RequireNonAlphanumeric = false;
        o.Password.RequireUppercase = false;
        o.Lockout.MaxFailedAccessAttempts = 8;
        o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        o.User.AllowedUserNameCharacters = "abcdefghijklmnopqrstuvwxyz0123456789._-";
    })
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders()
    .AddErrorDescriber<TurkishIdentityErrors>();

builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "ae_auth";
    o.Cookie.HttpOnly = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
    o.ExpireTimeSpan = TimeSpan.FromDays(14);
    o.SlidingExpiration = true;
    o.Events.OnRedirectToLogin = ctx =>
    {
        // Depo alt alan adı kendi giriş sayfasını kullanır; API isteklerine 401 döner
        if (ctx.Request.Path.StartsWithSegments("/depo/api") || ctx.Request.Path.StartsWithSegments("/panel/api"))
        {
            ctx.Response.StatusCode = 401;
            return Task.CompletedTask;
        }
        var login = ctx.Request.Path.StartsWithSegments("/depo") ? "/depo/giris" : "/panel/giris";
        ctx.Response.Redirect($"{login}?returnUrl={Uri.EscapeDataString(ctx.Request.Path + ctx.Request.QueryString)}");
        return Task.CompletedTask;
    };
    o.Events.OnRedirectToAccessDenied = ctx =>
    {
        ctx.Response.StatusCode = 403;
        return Task.CompletedTask;
    };
});

builder.Services.AddControllersWithViews(o =>
{
    o.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
    o.Filters.Add<SettingsFilter>();
    o.ModelBinderProviders.Insert(0, new AslanElektrik.Web.Infrastructure.DecimalBinderProvider());
});
builder.Services.AddAntiforgery(o => o.HeaderName = "X-CSRF-TOKEN");
builder.Services.AddMemoryCache();
// Türkçe karakterler HTML'de &#x131; gibi kodlanmasın
builder.Services.Configure<Microsoft.Extensions.WebEncoders.WebEncoderOptions>(o =>
    o.TextEncoderSettings = new System.Text.Encodings.Web.TextEncoderSettings(System.Text.Unicode.UnicodeRanges.All));
builder.Services.AddScoped<SiteSettings>();
builder.Services.AddScoped<StockService>();
builder.Services.AddScoped<Numbering>();
builder.Services.AddScoped<JobService>();
builder.Services.AddScoped<DemoData>();
builder.Services.AddSingleton<FileStorage>();
builder.Services.AddSingleton(config.GetSection("Mail").Get<MailOptions>() ?? new MailOptions());
builder.Services.AddSingleton<Mailer>();
builder.Services.AddHostedService(sp => sp.GetRequiredService<Mailer>());

builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = 429;
    // İletişim formu: IP başına saatte 5 gönderim
    o.AddPolicy("contact", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "x",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 5, Window = TimeSpan.FromHours(1) }));
    o.AddPolicy("login", ctx => RateLimitPartition.GetFixedWindowLimiter(
        ctx.Connection.RemoteIpAddress?.ToString() ?? "x",
        _ => new FixedWindowRateLimiterOptions { PermitLimit = 20, Window = TimeSpan.FromMinutes(15) }));
});

builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto | ForwardedHeaders.XForwardedHost;
    o.KnownIPNetworks.Clear();
    o.KnownProxies.Clear();
});

var app = builder.Build();

using (var scope = app.Services.CreateScope())
    await Seed.RunAsync(scope.ServiceProvider);

app.UseForwardedHeaders();
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/hata");
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/hata/{0}");

app.UseRequestLocalization(new RequestLocalizationOptions
{
    DefaultRequestCulture = new RequestCulture(Tr.Culture),
    SupportedCultures = [Tr.Culture],
    SupportedUICultures = [Tr.Culture],
});

app.Use(async (ctx, next) =>
{
    ctx.Response.Headers.XContentTypeOptions = "nosniff";
    ctx.Response.Headers["Referrer-Policy"] = "strict-origin-when-cross-origin";
    ctx.Response.Headers.XFrameOptions = "SAMEORIGIN";
    await next();
});

// depo.<alan-adı> → /depo/... (barkodlu depo ve saha uygulaması)
var depoPrefix = (config["Site:DepoSubdomain"] ?? "depo") + ".";
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Host.Host.StartsWith(depoPrefix, StringComparison.OrdinalIgnoreCase))
    {
        var p = ctx.Request.Path;
        if (!p.StartsWithSegments("/depo") && !p.StartsWithSegments("/lib") && !p.StartsWithSegments("/tema")
            && !p.StartsWithSegments("/css") && !p.StartsWithSegments("/js") && !p.StartsWithSegments("/img")
            && !p.StartsWithSegments("/uploads") && !p.StartsWithSegments("/ozel") && !p.StartsWithSegments("/hata"))
            ctx.Request.Path = "/depo" + (p == "/" ? "" : p.Value);
    }
    await next();
});

app.UseStaticFiles();
var storage = app.Services.GetRequiredService<FileStorage>();
Directory.CreateDirectory(storage.Root);
// Özel klasör statik olarak sunulmaz (bkz. FilesController)
app.Use(async (ctx, next) =>
{
    if (ctx.Request.Path.StartsWithSegments(FileStorage.UrlPrefix + "/" + FileStorage.PrivateFolder)) { ctx.Response.StatusCode = 404; return; }
    await next();
});
app.UseStaticFiles(new StaticFileOptions
{
    FileProvider = new PhysicalFileProvider(storage.Root),
    RequestPath = FileStorage.UrlPrefix,
    OnPrepareResponse = c => c.Context.Response.Headers.CacheControl = "public,max-age=2592000",
});

app.UseRouting();
app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();
app.MapControllerRoute("areas", "{area:exists}/{controller=Home}/{action=Index}/{id?}");
app.MapControllerRoute("default", "{controller=Home}/{action=Index}/{id?}");

app.Run();
