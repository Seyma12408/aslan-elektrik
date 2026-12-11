using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace AslanElektrik.Web.Services;

/// <summary>
/// Paneli denemek için tüm bölümlere örnek kayıtlar: müşteriler, iş emirleri, teklifler, talepler,
/// ölçümler, personel belgesi, ürün kataloğu, servis aracı ve stok hareketleri.
/// Her örnek kayıt işaretlidir (adında "(örnek)", notunda [ÖRNEK VERİ]) ve tek tuşla kaldırılır; gerçek kayıtlara dokunulmaz.
/// Barkodlar mağaza içi kullanıma ayrılmış "2…" EAN aralığındadır, gerçek ürün barkodlarıyla çakışmaz.
/// Web sitesinde ziyaretçilere görünen içeriğe (yorumlar, projeler) örnek eklenmez.
/// </summary>
public class DemoData(AppDbContext db, StockService stock, JobService jobs, Numbering numbering, IMemoryCache cache)
{
    public const string Marker = "[ÖRNEK VERİ]";
    public const string VanName = "Servis Aracı (örnek)";
    public const string RequestIp = "ornek-veri";
    public const string DocPrefix = "ÖRNEK-";
    public const string SeededKey = "demo_seeded";
    private const string CacheKey = "demo-loaded";
    private const string Prefix = "2905950";   // 7 hane + 5 hane sıra + kontrol hanesi

    private record Item(string Name, string Brand, string Category, string Unit, decimal Min, decimal Buy, decimal Sell, string Shelf, decimal Depot, decimal Van);

    private static readonly Item[] Items =
    [
        new("NYA 1,5 mm² kablo (kırmızı)", "Öznur", "Kablo", "m", 100, 6.5m, 9.9m, "A1", 400, 50),
        new("NYA 2,5 mm² kablo (siyah)", "Öznur", "Kablo", "m", 100, 10.2m, 14.9m, "A1", 300, 40),
        new("NYM 3x2,5 mm² kablo", "Hes", "Kablo", "m", 50, 38m, 52m, "A2", 180, 20),
        new("NYM 3x1,5 mm² kablo", "Hes", "Kablo", "m", 50, 26m, 36m, "A2", 35, 15),
        new("TTR 3x1,5 mm² kablo", "Öznur", "Kablo", "m", 50, 22m, 31m, "A3", 120, 0),
        new("CAT6 data kablosu", "Nexans", "Kablo", "m", 100, 9m, 14m, "A3", 305, 0),
        new("Viko Karre topraklı priz", "Viko", "Anahtar & Priz", "adet", 20, 58m, 89m, "B1", 64, 8),
        new("Viko Karre anahtar", "Viko", "Anahtar & Priz", "adet", 20, 52m, 79m, "B1", 48, 6),
        new("Viko Karre komütatör", "Viko", "Anahtar & Priz", "adet", 10, 61m, 92m, "B1", 7, 2),
        new("Makel ikili topraklı priz", "Makel", "Anahtar & Priz", "adet", 10, 74m, 110m, "B2", 22, 4),
        new("Schneider C16 otomatik sigorta", "Schneider", "Sigorta & Pano", "adet", 15, 115m, 165m, "C1", 40, 6),
        new("Schneider C25 otomatik sigorta", "Schneider", "Sigorta & Pano", "adet", 10, 118m, 170m, "C1", 18, 3),
        new("Kaçak akım rölesi 40A 30mA", "Schneider", "Sigorta & Pano", "adet", 5, 690m, 950m, "C2", 3, 1),
        new("12'li sıva üstü sigorta kutusu", "Elektro-Pano", "Sigorta & Pano", "adet", 3, 310m, 450m, "C3", 9, 0),
        new("LED panel 60x60 40W", "Cata", "Aydınlatma", "adet", 10, 420m, 590m, "D1", 26, 0),
        new("LED ampul 9W E27", "Philips", "Aydınlatma", "adet", 30, 42m, 65m, "D2", 120, 12),
        new("LED spot 7W GU10", "Cata", "Aydınlatma", "adet", 20, 48m, 75m, "D2", 14, 0),
        new("E27 porselen duy", "Viko", "Aydınlatma", "adet", 20, 18m, 30m, "D3", 75, 10),
        new("Klemens 2,5 mm² (12'li)", "Wago", "Sarf", "adet", 20, 35m, 55m, "E1", 90, 15),
        new("İzole bant (siyah)", "3M", "Sarf", "adet", 20, 14m, 25m, "E1", 60, 10),
        new("Kablo bağı 200 mm (100'lü)", "Klein", "Sarf", "paket", 10, 45m, 70m, "E2", 25, 3),
        new("Spiral boru 16 mm", "Elsan", "Sarf", "m", 100, 4.2m, 7m, "E3", 500, 50),
        new("Buat 70x70 sıva altı", "Elsan", "Sarf", "adet", 30, 9m, 15m, "E3", 140, 20),
        new("Topraklama çubuğu 1,5 m", "Bakırcı", "Topraklama", "adet", 5, 260m, 380m, "F1", 12, 2),
    ];

    public static string Barcode(int index)
    {
        var twelve = Prefix + (index + 1).ToString("00000");
        return twelve + BarcodeSvg.Ean13Check(twelve);
    }

    /// <summary>Panelde "örnek veriler var" uyarısı için (kısa süreli önbellekli).</summary>
    public async Task<bool> IsLoadedAsync()
    {
        if (cache.TryGetValue(CacheKey, out bool v)) return v;
        v = await db.Products.AnyAsync(p => p.Note == Marker && p.IsActive)
            || await db.Customers.AnyAsync(c => c.Notes != null && c.Notes.StartsWith(Marker))
            || await db.Jobs.AnyAsync(j => j.Description != null && j.Description.StartsWith(Marker));
        cache.Set(CacheKey, v, TimeSpan.FromMinutes(2));
        return v;
    }

    /// <summary>
    /// İlk açılışta bir kez çalışır: örnek veriler hiç yüklenmediyse yükler.
    /// Kullanıcı sonradan kaldırırsa bir daha eklenmez (ayar işareti kalır).
    /// </summary>
    public async Task SeedOnceAsync(string? userId, ILogger log)
    {
        if (await db.SiteSettings.AnyAsync(s => s.Key == SeededKey)) return;
        try
        {
            var n = await LoadAsync(userId);
            log.LogInformation("Örnek veriler yüklendi ({Count} kayıt).", n);
        }
        catch (Exception ex)
        {
            db.ChangeTracker.Clear();
            log.LogError(ex, "Örnek veriler yüklenemedi; uygulama normal çalışmaya devam ediyor.");
        }
        db.SiteSettings.Add(new SiteSetting { Key = SeededKey, Value = DateTime.UtcNow.ToString("O") });
        await db.SaveChangesAsync();
    }

    /// <summary>Tüm örnek verileri ekler; daha önce eklenmiş olanları atlar. Eklenen kayıt sayısını döner.</summary>
    public async Task<int> LoadAsync(string? userId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var added = await LoadStockAsync(userId);
        if (!await db.Customers.AnyAsync(c => c.Notes != null && c.Notes.StartsWith(Marker)))
            added += await LoadOperationsAsync(userId);
        await tx.CommitAsync();
        cache.Remove(CacheKey);
        return added;
    }

    /* ------------------------------------------------------------------ stok */
    private async Task<int> LoadStockAsync(string? userId)
    {
        var depotId = await stock.DefaultLocationIdAsync();
        var van = await db.StockLocations.FirstOrDefaultAsync(l => l.Name == VanName);
        if (van is null)
        {
            van = new StockLocation { Name = VanName, Kind = LocationKind.Arac, Plate = "01 AE 595", Vehicle = "Fiat Doblo", Sort = 10, AssignedUserId = userId };
            db.StockLocations.Add(van);
            await db.SaveChangesAsync();
        }

        var codes = Items.Select((_, i) => Barcode(i)).ToList();
        // Daha önce kaldırılırken arşivlenen örnek ürünleri yeniden etkinleştir
        await db.Products.Where(p => p.Note == Marker && !p.IsActive).ExecuteUpdateAsync(s => s.SetProperty(p => p.IsActive, true));
        if (!van.IsActive) { van.IsActive = true; await db.SaveChangesAsync(); }
        var existing = await db.Products.Where(p => p.Barcode != null && codes.Contains(p.Barcode)).Select(p => p.Barcode!).ToListAsync();
        var added = 0;
        for (var i = 0; i < Items.Length; i++)
        {
            var it = Items[i];
            if (existing.Contains(codes[i])) continue;
            var p = new Product
            {
                Barcode = codes[i], Name = it.Name, Brand = it.Brand, Category = it.Category, Unit = it.Unit,
                MinStock = it.Min, BuyPrice = it.Buy, SellPrice = it.Sell, Shelf = it.Shelf, Note = Marker,
            };
            db.Products.Add(p);
            await db.SaveChangesAsync();

            // Depoya mal kabulü, araca yükleme ve birkaç işte kullanım: gerçekçi bir hareket geçmişi
            await stock.ApplyAsync(p.Id, depotId, MovementType.Giris, it.Depot + it.Van + Used(it), userId, "Örnek veri · mal kabul");
            if (it.Van > 0) await stock.TransferAsync(p.Id, depotId, van.Id, it.Van, userId, "Örnek veri · araca yükleme");
            if (Used(it) > 0) await stock.ApplyAsync(p.Id, depotId, MovementType.Cikis, Used(it), userId, "Örnek veri · sahada kullanım");
            await db.SaveChangesAsync();
            added++;
        }
        // Araçta kritik seviye örneği: kaçak akım rölesi araçta en az 2 olmalı → sipariş listesine düşer
        var rcd = await db.Products.FirstOrDefaultAsync(p => p.Barcode == codes[12]);
        if (rcd != null)
        {
            var lv = await db.StockLevels.FindAsync(rcd.Id, van.Id);
            if (lv != null && lv.MinQty is null) { lv.MinQty = 2; await db.SaveChangesAsync(); }
        }
        return added;

        static decimal Used(Item it) => it.Unit == "m" ? 25 : it.Depot >= 10 ? 2 : 0;
    }

    /* --------------------------------------------- müşteriler, işler, teklifler */
    private async Task<int> LoadOperationsAsync(string? userId)
    {
        var today = Tr.Today;
        DateTime At(int dayOffset, int hour, int minute = 0) => Tr.ToUtc(today.AddDays(dayOffset).ToDateTime(new TimeOnly(hour, minute)));
        static string Mark(string text) => $"{Marker} {text}";
        var n = 0;

        /* Müşteriler */
        Customer C(string name, CustomerType type, string phone, string address, string note, string? tax = null, DateOnly? renewal = null, string district = "Ceyhan")
        {
            var c = new Customer
            {
                Name = name + " (örnek)", Type = type, Phone = phone, District = district, Address = address,
                Notes = Mark(note), TaxNumber = tax, TaxOffice = tax is null ? null : "Ceyhan", ContractRenewal = renewal,
                CreatedAt = DateTime.UtcNow.AddDays(-60),
            };
            db.Customers.Add(c);
            n++;
            return c;
        }
        var yilmaz = C("Mehmet Yılmaz", CustomerType.Bireysel, "0532 111 22 33", "Cumhuriyet Mah. 12. Sok. No:4 D:3, Ceyhan/Adana", "Daire tesisatı yenilendi, memnun kaldı.");
        var kaya = C("Ayşe Kaya", CustomerType.Bireysel, "0543 222 33 44", "Mithat Paşa Mah. Atatürk Cad. No:88, Ceyhan/Adana", "Müstakil ev, bahçe aydınlatması istiyor.");
        var demir = C("Demir Market", CustomerType.Kurumsal, "0322 613 44 55", "Küçükkırım Mah. İnönü Cad. No:21, Ceyhan/Adana", "Yıllık bakım sözleşmeli müşteri.", "1234567890", today.AddDays(18));
        var site = C("Yeşilvadi Sitesi Yönetimi", CustomerType.Kurumsal, "0322 613 55 66", "Yeşilvadi Sitesi, Adana–Ceyhan yolu, Ceyhan/Adana", "Ortak alan aydınlatma ve pano bakımı.", "9876543210", today.AddMonths(5));
        var ozturk = C("Hasan Öztürk", CustomerType.Bireysel, "0555 333 44 55", "Kiremithane Mah. 5. Sok. No:10, Yüreğir/Adana", "Elektrikli araç aldı, şarj ünitesi kurulacak.", district: "Yüreğir");
        var fabrika = C("Ceyhan Tekstil San. Ltd. Şti.", CustomerType.Kurumsal, "0322 614 77 88", "Organize Sanayi Bölgesi 3. Cad. No:7, Ceyhan/Adana", "Fabrika: periyodik ölçüm ve pano bakımı.", "5554443332", today.AddDays(40));
        var celik = C("Fatma Çelik", CustomerType.Bireysel, "0533 444 55 66", "Namık Kemal Mah. 18. Sok. No:2, Ceyhan/Adana", "Sigorta sık atıyor, arıza kaydı.");
        await db.SaveChangesAsync();

        db.CustomerEquipment.AddRange(
            new CustomerEquipment { CustomerId = demir.Id, Name = "Ana dağıtım panosu", Year = 2019, NextMaintenance = today.AddDays(12), Note = "Kompanzasyon panosu ile birlikte" },
            new CustomerEquipment { CustomerId = fabrika.Id, Name = "Jeneratör 150 kVA", Year = 2021, NextMaintenance = today.AddDays(45) },
            new CustomerEquipment { CustomerId = fabrika.Id, Name = "Paratoner", Year = 2018, NextMaintenance = today.AddDays(-5), Note = "Ölçüm zamanı geçti" },
            new CustomerEquipment { CustomerId = site.Id, Name = "Ortak alan aydınlatma panosu", Year = 2020, NextMaintenance = today.AddMonths(3) });
        await db.SaveChangesAsync();

        /* Ürünler (iş ve teklif satırları için) */
        var products = await db.Products.Where(p => p.Note == Marker && p.Barcode != null).ToDictionaryAsync(p => p.Barcode!);
        Product? P(int index) => products.GetValueOrDefault(Barcode(index));
        var depotId = await stock.DefaultLocationIdAsync();
        var vanId = await db.StockLocations.Where(l => l.Name == VanName).Select(l => (int?)l.Id).FirstOrDefaultAsync() ?? depotId;

        async Task Material(Job job, int index, decimal qty, int locationId)
        {
            var p = P(index);
            if (p is null) return;
            await stock.ApplyAsync(p.Id, locationId, MovementType.Cikis, qty, userId, $"İş {job.No}", job.Id, force: true);
            db.JobMaterials.Add(new JobMaterial { JobId = job.Id, ProductId = p.Id, LocationId = locationId, Name = p.Name, Unit = p.Unit, Qty = qty, UnitPrice = p.SellPrice ?? 0, UnitCost = p.BuyPrice ?? 0 });
            await db.SaveChangesAsync();
        }
        async Task<Job> NewJob(string title, JobType type, JobStatus status, Customer? c, DateTime? start, int minutes, string desc,
            JobPriority priority = JobPriority.Normal, bool assign = true, decimal hours = 0, decimal rate = 450)
        {
            var job = await jobs.CreateAsync(new Job
            {
                Title = title, Type = type, Status = JobStatus.Bekliyor, Priority = priority, CustomerId = c?.Id, Address = c?.Address,
                ContactPhone = c?.Phone, TechnicianId = assign ? userId : null, ScheduledStart = start, DurationMinutes = minutes,
                Description = Mark(desc), LaborHours = hours, LaborRate = rate, LaborCostRate = 200,
            });
            job.Status = status;
            if (status is JobStatus.Yolda or JobStatus.Sahada or JobStatus.Tamamlandi) job.StartedAt = start;
            if (status == JobStatus.Tamamlandi)
            {
                job.CompletedAt = start?.AddMinutes(minutes);
                foreach (var item in job.Checklist) { item.Done = true; item.DoneAt = job.CompletedAt; }
            }
            if (status == JobStatus.Sahada)
                foreach (var item in job.Checklist.Where(x => x.IsSafety)) { item.Done = true; item.DoneAt = DateTime.UtcNow; }
            await db.SaveChangesAsync();
            n++;
            return job;
        }

        var j1 = await NewJob("Daire elektrik tesisatı yenileme", JobType.Tesisat, JobStatus.Tamamlandi, yilmaz, At(-3, 9), 480,
            "3+1 dairenin tüm hatları yenilendi, priz ve anahtarlar değiştirildi.", hours: 16);
        await Material(j1, 1, 120, depotId);
        await Material(j1, 6, 14, depotId);
        await Material(j1, 7, 9, depotId);
        await Material(j1, 10, 6, depotId);
        await Material(j1, 18, 4, depotId);
        await db.Entry(j1).Collection(j => j.Materials).LoadAsync();
        j1.SignedBy = "Mehmet Yılmaz";
        j1.PaidAmount = j1.GrandTotal;
        db.Measurements.AddRange(
            new Measurement { JobId = j1.Id, CustomerId = yilmaz.Id, Type = MeasurementType.Topraklama, Value = 3.2m, Point = "Daire ana pano", MeasuredAt = today.AddDays(-3), NextDue = today.AddYears(1), MeasuredById = userId, Note = Marker },
            new Measurement { JobId = j1.Id, CustomerId = yilmaz.Id, Type = MeasurementType.Rcd, Value = 24m, Point = "Kaçak akım rölesi", MeasuredAt = today.AddDays(-3), NextDue = today.AddYears(1), MeasuredById = userId, Note = Marker });
        await db.SaveChangesAsync();

        var j2 = await NewJob("Sigorta sürekli atıyor – arıza tespiti", JobType.Ariza, JobStatus.Sahada, celik, At(0, 9, 30), 90,
            "Mutfak hattında kaçak şüphesi. Müşteri akşam 18:00'e kadar evde.", JobPriority.Acil, hours: 1.5m);
        await Material(j2, 12, 1, vanId);

        await NewJob("Pano yenileme ve kaçak akım rölesi montajı", JobType.Pano, JobStatus.Planlandi, kaya, At(1, 10), 180,
            "Eski sigorta kutusu sökülecek, 12'li pano ve kaçak akım rölesi takılacak.", hours: 3);
        await NewJob("Bahçe aydınlatması kurulumu", JobType.Aydinlatma, JobStatus.Planlandi, kaya, At(3, 14), 240,
            "Bahçe yoluna 8 adet direk tipi armatür, zamanlayıcılı.", hours: 4);
        var j5 = await NewJob("Periyodik topraklama ve izolasyon ölçümü", JobType.Olcum, JobStatus.Tamamlandi, fabrika, At(-30, 8), 300,
            "Yıllık periyodik kontrol. Rapor müşteriye e-postayla gönderildi.", hours: 5, rate: 600);
        db.Measurements.AddRange(
            new Measurement { JobId = j5.Id, CustomerId = fabrika.Id, Type = MeasurementType.Topraklama, Value = 4.1m, Point = "Trafo topraklaması", MeasuredAt = today.AddDays(-30), NextDue = today.AddDays(335), MeasuredById = userId, Note = Marker },
            new Measurement { JobId = j5.Id, CustomerId = fabrika.Id, Type = MeasurementType.Izolasyon, Value = 0.6m, Point = "Dokuma salonu priz hattı", MeasuredAt = today.AddDays(-30), NextDue = today.AddDays(20), MeasuredById = userId, Note = Mark("Sınır dışı: hat yenilenmeli") },
            new Measurement { JobId = j5.Id, CustomerId = fabrika.Id, Type = MeasurementType.Paratoner, Value = 12.5m, Point = "Çatı paratoneri", MeasuredAt = today.AddDays(-30), NextDue = today.AddDays(10), MeasuredById = userId, Note = Mark("Sınır dışı: ek çubuk çakılmalı") });
        await db.SaveChangesAsync();

        var j6 = await NewJob("Elektrikli araç şarj ünitesi montajı", JobType.SarjIstasyonu, JobStatus.Bekliyor, ozturk, null, 240,
            "7,4 kW duvar tipi şarj ünitesi, otoparka 25 m hat çekilecek. Tarih müşteriyle netleşecek.", assign: false);
        await NewJob("Market kamera sistemi kurulumu", JobType.ZayifAkim, JobStatus.Iptal, demir, At(-5, 10), 360,
            "Müşteri başka firmayla anlaştı, iptal edildi.");
        await NewJob("Yıllık pano bakımı", JobType.Bakim, JobStatus.Yolda, demir, At(0, 13), 120,
            "Bakım sözleşmesi kapsamında. Termal kamera ile kontrol yapılacak.", hours: 2);
        await NewJob("Site ortak alan aydınlatma arızası", JobType.Ariza, JobStatus.Bekliyor, site, null, 120,
            "B blok merdiven otomatiği çalışmıyor.", JobPriority.Acil, assign: false);

        /* Teklifler */
        async Task<Quote> NewQuote(string title, Customer c, QuoteStatus status, int daysAgo, (int Index, decimal Qty)[] lines, (string Desc, decimal Qty, string Unit, decimal Price)[] labor, int? jobId = null)
        {
            var q = new Quote
            {
                No = await numbering.NextQuoteNoAsync(), Title = title, CustomerId = c.Id, Address = c.Address, Status = status,
                ValidUntil = today.AddDays(15 - daysAgo), PaymentTerms = "%50 peşin, kalanı iş tesliminde", VatRate = 20,
                Notes = Mark("Fiyatlara KDV dahil değildir."), CreatedAt = DateTime.UtcNow.AddDays(-daysAgo),
                SentAt = status == QuoteStatus.Taslak ? null : DateTime.UtcNow.AddDays(-daysAgo), JobId = jobId,
            };
            var sort = 0;
            foreach (var (index, qty) in lines)
            {
                var p = P(index);
                if (p is null) continue;
                q.Items.Add(new QuoteItem { ProductId = p.Id, Description = p.Name, Qty = qty, Unit = p.Unit, UnitPrice = p.SellPrice ?? 0, UnitCost = p.BuyPrice ?? 0, Sort = sort++ });
            }
            foreach (var (desc, qty, unit, price) in labor)
                q.Items.Add(new QuoteItem { Description = desc, Qty = qty, Unit = unit, UnitPrice = price, UnitCost = Math.Round(price * 0.45m, 2), Sort = sort++ });
            db.Quotes.Add(q);
            await db.SaveChangesAsync();
            n++;
            return q;
        }
        await NewQuote("Pano yenileme teklifi", kaya, QuoteStatus.Kabul, 6, [(13, 1), (12, 1), (10, 6)], [("İşçilik: pano sökme ve montaj", 3, "saat", 450)]);
        await NewQuote("Bahçe aydınlatması teklifi", kaya, QuoteStatus.Gonderildi, 3, [(16, 8), (4, 60), (21, 60)], [("İşçilik: kazı, boru ve armatür montajı", 6, "saat", 450)]);
        var q3 = await NewQuote("Şarj ünitesi montaj teklifi", ozturk, QuoteStatus.IseDonustu, 9, [(2, 25), (12, 1)], [("7,4 kW duvar tipi şarj ünitesi", 1, "adet", 18500), ("İşçilik: hat çekimi ve montaj", 4, "saat", 500)], j6.Id);
        j6.QuoteId = q3.Id;
        await NewQuote("Market kamera sistemi teklifi", demir, QuoteStatus.Red, 20, [(5, 120)], [("8 kanal kayıt cihazı ve 6 kamera", 1, "takım", 21000), ("Kurulum işçiliği", 8, "saat", 450)]);
        await NewQuote("Site LED dönüşümü", site, QuoteStatus.Taslak, 1, [(14, 24), (15, 40)], [("İşçilik: armatür değişimi", 10, "saat", 450)]);
        await db.SaveChangesAsync();

        /* Siteden gelen talepler */
        void R(string name, string phone, string service, string message, RequestStatus status, bool urgent, int hoursAgo, Customer? c = null)
        {
            db.ContactRequests.Add(new ContactRequest
            {
                Name = name + " (örnek)", Phone = phone, ServiceName = service, Message = message, Status = status, IsUrgent = urgent,
                CustomerId = c?.Id, CreatedAt = DateTime.UtcNow.AddHours(-hoursAgo), Ip = RequestIp,
            });
            n++;
        }
        R("Zeynep Arslan", "0536 777 88 99", "Arıza Tespit ve Onarım", "Evde bir oda tamamen elektriksiz kaldı, sigorta atmış görünmüyor. Bugün gelebilir misiniz?", RequestStatus.Yeni, true, 2);
        R("Ali Koç", "0542 888 99 00", "Elektrikli Araç Şarj İstasyonu", "Apartman otoparkına şarj ünitesi taktırmak istiyoruz, yönetim onayı var. Fiyat alabilir miyim?", RequestStatus.Yeni, false, 20);
        R("Emine Şahin", "0530 999 00 11", "Aydınlatma Sistemleri", "Dükkânın vitrin aydınlatmasını LED'e çevirmek istiyorum.", RequestStatus.Arandi, false, 50);
        R("Ayşe Kaya", "0543 222 33 44", "Pano Montajı ve Bakımı", "Eski sigorta kutusunu yeniletmek istiyorum.", RequestStatus.TeklifVerildi, false, 170, kaya);
        await db.SaveChangesAsync();

        /* Müşteri bazlı ölçüm (işe bağlı değil) */
        db.Measurements.Add(new Measurement { CustomerId = demir.Id, Type = MeasurementType.Topraklama, Value = 6.8m, Point = "Market ana pano", MeasuredAt = today.AddDays(-340), NextDue = today.AddDays(25), MeasuredById = userId, Note = Marker });
        n++;

        /* Personel belgeleri (yöneticiye) */
        if (userId != null)
        {
            db.StaffDocuments.AddRange(
                new StaffDocument { UserId = userId, Name = "EKAT belgesi", DocumentNo = DocPrefix + "EKAT-1234", IssuedAt = today.AddYears(-5).AddDays(20), ExpiresAt = today.AddDays(20) },
                new StaffDocument { UserId = userId, Name = "İSG eğitimi", DocumentNo = DocPrefix + "ISG-5678", IssuedAt = today.AddMonths(-4), ExpiresAt = today.AddMonths(8) });
            n += 2;
        }
        await db.SaveChangesAsync();
        return n;
    }

    /// <summary>Tüm örnek kayıtları kaldırır. Gerçek kayıtlara dokunmaz. Kaldırılan kayıt sayısını döner.</summary>
    public async Task<int> RemoveAsync()
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var n = 0;
        var jobIds = await db.Jobs.Where(j => j.Description != null && j.Description.StartsWith(Marker)).Select(j => j.Id).ToListAsync();
        await db.StockMovements.Where(m => m.JobId != null && jobIds.Contains(m.JobId.Value)).ExecuteUpdateAsync(x => x.SetProperty(m => m.JobId, (int?)null));
        await db.ContactRequests.Where(r => r.JobId != null && jobIds.Contains(r.JobId.Value)).ExecuteUpdateAsync(x => x.SetProperty(r => r.JobId, (int?)null));
        await db.Quotes.Where(q => q.JobId != null && jobIds.Contains(q.JobId.Value)).ExecuteUpdateAsync(x => x.SetProperty(q => q.JobId, (int?)null));
        n += await db.Jobs.Where(j => jobIds.Contains(j.Id)).ExecuteDeleteAsync();   // kontrol listesi, malzeme, foto, ölçüm birlikte silinir
        n += await db.Quotes.Where(q => q.Notes != null && q.Notes.StartsWith(Marker)).ExecuteDeleteAsync();
        n += await db.ContactRequests.Where(r => r.Ip == RequestIp).ExecuteDeleteAsync();
        n += await db.Measurements.Where(m => m.Note != null && m.Note.StartsWith(Marker)).ExecuteDeleteAsync();
        n += await db.StaffDocuments.Where(d => d.DocumentNo != null && d.DocumentNo.StartsWith(DocPrefix)).ExecuteDeleteAsync();
        n += await db.Customers.Where(c => c.Notes != null && c.Notes.StartsWith(Marker)).ExecuteDeleteAsync();   // ekipman birlikte silinir

        var productIds = await db.Products.Where(p => p.Note == Marker).Select(p => p.Id).ToListAsync();
        await db.JobMaterials.Where(m => m.ProductId != null && productIds.Contains(m.ProductId.Value)).ExecuteUpdateAsync(x => x.SetProperty(m => m.ProductId, (int?)null));
        await db.QuoteItems.Where(i => i.ProductId != null && productIds.Contains(i.ProductId.Value)).ExecuteUpdateAsync(x => x.SetProperty(i => i.ProductId, (int?)null));
        await db.StockMovements.Where(m => productIds.Contains(m.ProductId)).ExecuteDeleteAsync();
        await db.StockLevels.Where(l => productIds.Contains(l.ProductId)).ExecuteDeleteAsync();
        n += await db.Products.Where(p => productIds.Contains(p.Id)).ExecuteDeleteAsync();

        var van = await db.StockLocations.FirstOrDefaultAsync(l => l.Name == VanName);
        if (van != null)
        {
            var inUse = await db.StockMovements.AnyAsync(m => m.LocationId == van.Id) || await db.StockLevels.AnyAsync(l => l.LocationId == van.Id && l.Qty != 0);
            if (inUse) van.IsActive = false;
            else
            {
                await db.StockLevels.Where(l => l.LocationId == van.Id).ExecuteDeleteAsync();
                db.StockLocations.Remove(van);
            }
            await db.SaveChangesAsync();
            n++;
        }
        await tx.CommitAsync();
        cache.Remove(CacheKey);
        return n;
    }
}
