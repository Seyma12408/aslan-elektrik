using AslanElektrik.Web.Data;
using AslanElektrik.Web.Models;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Services;

public class StockException(string message, bool needsForce = false) : Exception(message)
{
    public bool NeedsForce { get; } = needsForce;
}

/// <summary>Tüm stok değişiklikleri buradan geçer: seviye güncellenir, hareket kaydı yazılır.</summary>
public class StockService(AppDbContext db)
{
    public async Task<int> DefaultLocationIdAsync() =>
        await db.StockLocations.Where(l => l.IsActive).OrderBy(l => l.Kind == LocationKind.Arac).ThenBy(l => l.Sort).ThenBy(l => l.Id).Select(l => l.Id).FirstAsync();

    /// <summary>
    /// Hareket uygular. Giriş/Çıkış için qty pozitif miktardır; Sayım için yeni değerdir.
    /// Çağıran SaveChanges yapmalıdır (işlem bütünlüğü için).
    /// </summary>
    public async Task<StockLevel> ApplyAsync(int productId, int locationId, MovementType type, decimal qty,
        string? userId, string? note = null, int? jobId = null, bool force = false, MovementType? logAs = null)
    {
        if (qty < 0 || (type != MovementType.Sayim && qty == 0)) throw new StockException("Geçersiz miktar.");

        var product = await db.Products.FindAsync(productId) ?? throw new StockException("Ürün bulunamadı.");
        var level = await db.StockLevels.FindAsync(productId, locationId);
        if (level is null)
        {
            if (!await db.StockLocations.AnyAsync(l => l.Id == locationId)) throw new StockException("Stok yeri bulunamadı.");
            level = new StockLevel { ProductId = productId, LocationId = locationId, Qty = 0 };
            db.StockLevels.Add(level);
        }

        var after = type switch
        {
            MovementType.Giris => level.Qty + qty,
            MovementType.Cikis => level.Qty - qty,
            MovementType.Sayim => qty,
            _ => throw new StockException("Geçersiz hareket türü."),
        };
        if (type == MovementType.Cikis && after < 0 && !force)
            throw new StockException($"Bu konumda yalnızca {Tr.Num(level.Qty)} {product.Unit} görünüyor.", needsForce: true);

        level.Qty = after;
        product.UpdatedAt = DateTime.UtcNow;
        db.StockMovements.Add(new StockMovement
        {
            ProductId = productId,
            LocationId = locationId,
            Type = logAs ?? type,
            Qty = type == MovementType.Cikis ? -qty : qty,
            QtyAfter = after,
            Note = note,
            JobId = jobId,
            UserId = userId,
        });
        return level;
    }

    /// <summary>Bir konumdan diğerine aktarım (araç yükleme vb.).</summary>
    public async Task TransferAsync(int productId, int fromId, int toId, decimal qty, string? userId, string? note, bool force = false)
    {
        if (fromId == toId) throw new StockException("Kaynak ve hedef aynı olamaz.");
        var names = await db.StockLocations.Where(l => l.Id == fromId || l.Id == toId).ToDictionaryAsync(l => l.Id, l => l.Name);
        await ApplyAsync(productId, fromId, MovementType.Cikis, qty, userId, $"→ {names.GetValueOrDefault(toId)} {note}".Trim(), force: force, logAs: MovementType.Transfer);
        await ApplyAsync(productId, toId, MovementType.Giris, qty, userId, $"← {names.GetValueOrDefault(fromId)} {note}".Trim(), logAs: MovementType.Transfer);
    }
}
