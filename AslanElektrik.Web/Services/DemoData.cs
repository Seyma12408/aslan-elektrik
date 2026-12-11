using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Services;

/// <summary>
/// Denemek için örnek ürün kataloğu, servis aracı ve stok hareketleri.
/// Barkodlar mağaza içi kullanıma ayrılmış "2…" EAN aralığındadır, gerçek ürünlerle çakışmaz.
/// Tüm örnek kayıtlar işaretlidir ve tek tuşla kaldırılabilir.
/// </summary>
public class DemoData(AppDbContext db, StockService stock)
{
    public const string Marker = "[ÖRNEK VERİ]";
    public const string VanName = "Servis Aracı (örnek)";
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

    public Task<bool> IsLoadedAsync() => db.Products.AnyAsync(p => p.Note == Marker && p.IsActive);

    /// <summary>Örnek verileri ekler; daha önce eklenenleri atlar. Eklenen ürün sayısını döner.</summary>
    public async Task<int> LoadAsync(string? userId)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var depotId = await stock.DefaultLocationIdAsync();
        var van = await db.StockLocations.FirstOrDefaultAsync(l => l.Name == VanName);
        if (van is null)
        {
            van = new StockLocation { Name = VanName, Kind = LocationKind.Arac, Plate = "01 AE 595", Vehicle = "Fiat Doblo", Sort = 10 };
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
        await tx.CommitAsync();
        return added;

        static decimal Used(Item it) => it.Unit == "m" ? 25 : it.Depot >= 10 ? 2 : 0;
    }

    /// <summary>Örnek ürünleri kaldırır. İşlerde kullanılmış olanlar silinmez, arşivlenir.</summary>
    public async Task<(int Deleted, int Archived)> RemoveAsync()
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        var products = await db.Products.Where(p => p.Note == Marker).ToListAsync();
        var ids = products.Select(p => p.Id).ToList();
        var used = await db.JobMaterials.Where(m => m.ProductId != null && ids.Contains(m.ProductId.Value)).Select(m => m.ProductId!.Value).Distinct().ToListAsync();
        int deleted = 0, archived = 0;
        foreach (var p in products)
        {
            if (used.Contains(p.Id)) { p.IsActive = false; archived++; }
            else { db.Products.Remove(p); deleted++; }   // seviye ve hareketler birlikte silinir
        }
        await db.SaveChangesAsync();

        var van = await db.StockLocations.FirstOrDefaultAsync(l => l.Name == VanName);
        if (van != null)
        {
            var inUse = await db.StockMovements.AnyAsync(m => m.LocationId == van.Id) || await db.JobMaterials.AnyAsync(m => m.LocationId == van.Id);
            if (inUse) van.IsActive = false;
            else
            {
                db.StockLevels.RemoveRange(db.StockLevels.Where(l => l.LocationId == van.Id));
                db.StockLocations.Remove(van);
            }
            await db.SaveChangesAsync();
        }
        await tx.CommitAsync();
        return (deleted, archived);
    }
}
