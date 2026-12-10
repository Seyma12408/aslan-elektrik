using System.Globalization;
using System.Text;
using AslanElektrik.Web.Models;

namespace AslanElektrik.Web.Services;

/// <summary>Türkçe biçimlendirme, saat dilimi ve etiket yardımcıları.</summary>
public static class Tr
{
    public static readonly CultureInfo Culture = CultureInfo.GetCultureInfo("tr-TR");
    public static readonly TimeZoneInfo Zone = TimeZoneInfo.FindSystemTimeZoneById("Europe/Istanbul");

    /* ---------- Saat ---------- */
    public static System.DateTime Now => ToLocal(DateTime.UtcNow);
    public static DateOnly Today => DateOnly.FromDateTime(Now);
    public static System.DateTime ToLocal(System.DateTime utc) => TimeZoneInfo.ConvertTimeFromUtc(System.DateTime.SpecifyKind(utc, System.DateTimeKind.Utc), Zone);
    public static System.DateTime ToUtc(System.DateTime local) => TimeZoneInfo.ConvertTimeToUtc(System.DateTime.SpecifyKind(local, System.DateTimeKind.Unspecified), Zone);
    /// <summary>Yerel günün başlangıcı (UTC).</summary>
    public static System.DateTime DayStartUtc(DateOnly day) => ToUtc(day.ToDateTime(TimeOnly.MinValue));

    public static string Date(System.DateTime? utc) => utc is null ? "" : ToLocal(utc.Value).ToString("dd.MM.yyyy", Culture);
    public static string DateTimeText(System.DateTime? utc) => utc is null ? "" : ToLocal(utc.Value).ToString("dd.MM.yyyy HH:mm", Culture);
    public static string Time(System.DateTime? utc) => utc is null ? "" : ToLocal(utc.Value).ToString("HH:mm", Culture);
    public static string Date(DateOnly? d) => d?.ToString("dd.MM.yyyy", Culture) ?? "";
    public static string Month(DateOnly? d) => d?.ToString("MMMM yyyy", Culture) ?? "";
    public static string LongDate(System.DateTime utc) => ToLocal(utc).ToString("d MMMM yyyy, dddd", Culture);
    public static string Ago(System.DateTime utc)
    {
        var s = System.DateTime.UtcNow - utc;
        if (s.TotalMinutes < 1) return "şimdi";
        if (s.TotalMinutes < 60) return $"{(int)s.TotalMinutes} dk önce";
        if (s.TotalHours < 24) return $"{(int)s.TotalHours} saat önce";
        if (s.TotalDays < 30) return $"{(int)s.TotalDays} gün önce";
        return Date(utc);
    }
    /// <summary>input[type=datetime-local] değeri</summary>
    public static string InputDateTime(System.DateTime? utc) => utc is null ? "" : ToLocal(utc.Value).ToString("yyyy-MM-ddTHH:mm", CultureInfo.InvariantCulture);
    public static string InputDate(DateOnly? d) => d?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) ?? "";

    /* ---------- Sayı / para ---------- */
    public static string Money(decimal? v) => v is null ? "—" : "₺" + v.Value.ToString("N2", Culture);
    public static string Money0(decimal v) => "₺" + v.ToString("N0", Culture);
    public static string Num(decimal? v) => v is null ? "" : v.Value.ToString("0.###", Culture);
    public static string Input(decimal? v) => v is null ? "" : v.Value.ToString("0.###", CultureInfo.InvariantCulture);

    /// <summary>"12,5" veya "12.5" → 12.5</summary>
    public static decimal? ParseDecimal(string? s)
    {
        if (string.IsNullOrWhiteSpace(s)) return null;
        s = s.Trim().Replace(" ", "").Replace("₺", "");
        if (s.Contains(',') && s.Contains('.')) s = s.Replace(".", "");
        s = s.Replace(',', '.');
        return decimal.TryParse(s, NumberStyles.Number, CultureInfo.InvariantCulture, out var d) ? d : null;
    }

    public static string TelHref(string? phone) => "tel:" + new string((phone ?? "").Where(c => char.IsDigit(c) || c == '+').ToArray());
    /// <summary>0532… → 90532… (wa.me için)</summary>
    public static string WhatsAppNumber(string? phone)
    {
        var d = new string((phone ?? "").Where(char.IsDigit).ToArray());
        if (d.StartsWith("0")) d = "9" + d;
        else if (d.Length == 10) d = "90" + d;
        return d;
    }

    public static string Slugify(string text)
    {
        var map = new Dictionary<char, string> { ['ç'] = "c", ['ğ'] = "g", ['ı'] = "i", ['ö'] = "o", ['ş'] = "s", ['ü'] = "u", ['Ç'] = "c", ['Ğ'] = "g", ['İ'] = "i", ['I'] = "i", ['Ö'] = "o", ['Ş'] = "s", ['Ü'] = "u" };
        var sb = new StringBuilder();
        foreach (var ch in text) sb.Append(map.TryGetValue(ch, out var r) ? r : ch.ToString());
        var s = sb.ToString().ToLowerInvariant();
        s = System.Text.RegularExpressions.Regex.Replace(s, "[^a-z0-9]+", "-").Trim('-');
        return s.Length == 0 ? "sayfa" : s.Length > 80 ? s[..80] : s;
    }

    public static string Paragraphs(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        var parts = System.Text.RegularExpressions.Regex.Split(text.Trim(), @"\r?\n\s*\r?\n");
        return string.Concat(parts.Select(p => "<p>" + System.Net.WebUtility.HtmlEncode(p.Trim()).Replace("\n", "<br>") + "</p>"));
    }

    /* ---------- Etiketler ---------- */
    public static string Label(JobType t) => t switch
    {
        JobType.Tesisat => "Elektrik tesisatı",
        JobType.Ariza => "Arıza / onarım",
        JobType.Pano => "Pano montajı",
        JobType.Aydinlatma => "Aydınlatma",
        JobType.Topraklama => "Topraklama",
        JobType.ZayifAkim => "Zayıf akım / kamera",
        JobType.SarjIstasyonu => "Şarj istasyonu",
        JobType.Olcum => "Ölçüm & rapor",
        JobType.Bakim => "Periyodik bakım",
        _ => "Diğer",
    };
    public static string Label(JobStatus s) => s switch
    {
        JobStatus.Bekliyor => "Atanmadı",
        JobStatus.Planlandi => "Planlandı",
        JobStatus.Yolda => "Yolda",
        JobStatus.Sahada => "Sahada",
        JobStatus.Tamamlandi => "Tamamlandı",
        JobStatus.Iptal => "İptal",
        _ => s.ToString(),
    };
    public static string Css(JobStatus s) => s switch
    {
        JobStatus.Bekliyor => "gray",
        JobStatus.Planlandi => "slate",
        JobStatus.Yolda => "blue",
        JobStatus.Sahada => "amber",
        JobStatus.Tamamlandi => "green",
        JobStatus.Iptal => "red",
        _ => "gray",
    };
    public static string Label(QuoteStatus s) => s switch
    {
        QuoteStatus.Taslak => "Taslak",
        QuoteStatus.Gonderildi => "Gönderildi",
        QuoteStatus.Kabul => "Kabul edildi",
        QuoteStatus.Red => "Reddedildi",
        QuoteStatus.IseDonustu => "İşe dönüştü",
        _ => s.ToString(),
    };
    public static string Css(QuoteStatus s) => s switch
    {
        QuoteStatus.Taslak => "gray",
        QuoteStatus.Gonderildi => "blue",
        QuoteStatus.Kabul => "green",
        QuoteStatus.Red => "red",
        QuoteStatus.IseDonustu => "violet",
        _ => "gray",
    };
    public static string Label(RequestStatus s) => s switch
    {
        RequestStatus.Yeni => "Yeni",
        RequestStatus.Arandi => "Arandı",
        RequestStatus.TeklifVerildi => "Teklif verildi",
        RequestStatus.IseDonustu => "İşe dönüştü",
        RequestStatus.Kapandi => "Kapandı",
        _ => s.ToString(),
    };
    public static string Css(RequestStatus s) => s switch
    {
        RequestStatus.Yeni => "amber",
        RequestStatus.Arandi => "blue",
        RequestStatus.TeklifVerildi => "violet",
        RequestStatus.IseDonustu => "green",
        _ => "gray",
    };
    public static string Label(MeasurementType t) => t switch
    {
        MeasurementType.Topraklama => "Topraklama",
        MeasurementType.Izolasyon => "İzolasyon",
        MeasurementType.Rcd => "RCD açma",
        MeasurementType.Paratoner => "Paratoner",
        _ => t.ToString(),
    };
    public static string Label(MovementType t) => t switch
    {
        MovementType.Giris => "Giriş",
        MovementType.Cikis => "Çıkış",
        MovementType.Sayim => "Sayım",
        MovementType.Transfer => "Transfer",
        _ => t.ToString(),
    };
    public static string Label(PhotoKind k) => k switch { PhotoKind.Oncesi => "Öncesi", PhotoKind.Sonrasi => "Sonrası", _ => "Diğer" };
    public static string Label(ProjectCategory c) => c switch { ProjectCategory.Konut => "Konut", ProjectCategory.Isyeri => "İş yeri", _ => "Sanayi" };
    public static string Label(CustomerType c) => c == CustomerType.Kurumsal ? "Kurumsal" : "Bireysel";
    public static string Label(LocationKind k) => k == LocationKind.Arac ? "Servis aracı" : "Depo";
}
