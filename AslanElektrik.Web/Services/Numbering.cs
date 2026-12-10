using AslanElektrik.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Services;

/// <summary>İş emri ve teklif numaraları: 2026-0001 biçiminde, yıla göre sıralı.</summary>
public class Numbering(AppDbContext db)
{
    public Task<string> NextJobNoAsync() => NextAsync(db.Jobs.Select(j => j.No));
    public Task<string> NextQuoteNoAsync() => NextAsync(db.Quotes.Select(q => q.No));

    private static async Task<string> NextAsync(IQueryable<string> numbers)
    {
        var prefix = Tr.Now.Year + "-";
        var last = await numbers.Where(n => n.StartsWith(prefix)).OrderByDescending(n => n).FirstOrDefaultAsync();
        var seq = last is not null && int.TryParse(last[prefix.Length..], out var n) ? n + 1 : 1;
        return $"{prefix}{seq:0000}";
    }
}
