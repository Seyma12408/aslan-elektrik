using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;

namespace AslanElektrik.Web.Models;

/* =====================================================================
 *  Kullanıcılar / ekip
 * ===================================================================== */
public static class Roles
{
    public const string Yonetici = "Yonetici";   // her şey
    public const string Ofis = "Ofis";           // panel (ayarlar ve kullanıcılar hariç)
    public const string Teknisyen = "Teknisyen"; // saha/depo uygulaması

    public const string PanelRoles = Yonetici + "," + Ofis;
    public static readonly string[] All = [Yonetici, Ofis, Teknisyen];

    public static string Label(string? role) => role switch
    {
        Yonetici => "Yönetici",
        Ofis => "Ofis",
        Teknisyen => "Teknisyen",
        _ => "—",
    };
}

public class AppUser : IdentityUser
{
    [MaxLength(100)] public string FullName { get; set; } = "";
    [MaxLength(50)] public string? Title { get; set; }          // Usta, Kalfa, Ölçüm uzmanı…
    [MaxLength(9)] public string Color { get; set; } = "#2563eb"; // takvim/avatar rengi
    public bool IsActive { get; set; } = true;
    public bool IsTechnician { get; set; }                       // takvimde satır olarak görünsün
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    // Saha uygulamasından gelen son konum (canlı saha haritası)
    public double? LastLat { get; set; }
    public double? LastLng { get; set; }
    public DateTime? LastSeenAt { get; set; }

    [NotMapped]
    public string Initials
    {
        get
        {
            var parts = (string.IsNullOrWhiteSpace(FullName) ? UserName ?? "?" : FullName)
                .Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return parts.Length >= 2
                ? $"{parts[0][0]}{parts[^1][0]}".ToUpperInvariant()
                : (parts.FirstOrDefault() ?? "?")[..1].ToUpperInvariant();
        }
    }
    [NotMapped] public string DisplayName => string.IsNullOrWhiteSpace(FullName) ? UserName ?? "" : FullName;

    public List<StaffDocument> Documents { get; set; } = [];
}

/** Personel belgeleri (EKAT, İSG, yüksekte çalışma…) — bitiş tarihi takibi */
public class StaffDocument
{
    public int Id { get; set; }
    [MaxLength(450)] public string UserId { get; set; } = "";
    public AppUser? User { get; set; }
    [MaxLength(120), Required] public string Name { get; set; } = "";
    [MaxLength(80)] public string? DocumentNo { get; set; }
    public DateOnly? IssuedAt { get; set; }
    public DateOnly? ExpiresAt { get; set; }
    [MaxLength(300)] public string? FilePath { get; set; }
}

/* =====================================================================
 *  Web sitesi içeriği
 * ===================================================================== */
public class SiteSetting
{
    [Key, MaxLength(60)] public string Key { get; set; } = "";
    public string? Value { get; set; }
}

public class SiteService
{
    public int Id { get; set; }
    [MaxLength(150), Required] public string Title { get; set; } = "";
    [MaxLength(160), Required] public string Slug { get; set; } = "";
    [MaxLength(40)] public string Icon { get; set; } = "icon-socket";
    [MaxLength(500)] public string? Summary { get; set; }
    public string? Body { get; set; }
    [MaxLength(300)] public string? ImagePath { get; set; }
    public int Sort { get; set; }
    public bool IsActive { get; set; } = true;
}

public enum ProjectCategory { Konut, Isyeri, Sanayi }

public class SiteProject
{
    public int Id { get; set; }
    [MaxLength(150), Required] public string Title { get; set; } = "";
    [MaxLength(150)] public string? Location { get; set; }
    [MaxLength(2000)] public string? Summary { get; set; }
    public ProjectCategory Category { get; set; } = ProjectCategory.Konut;
    [MaxLength(300)] public string? ImagePath { get; set; }
    public DateOnly? DoneAt { get; set; }
    public int Sort { get; set; }
    public bool IsActive { get; set; } = true;
}

public class Testimonial
{
    public int Id { get; set; }
    [MaxLength(100), Required] public string Name { get; set; } = "";
    [MaxLength(100)] public string? Location { get; set; }
    [MaxLength(1000), Required] public string Text { get; set; } = "";
    public int Rating { get; set; } = 5;
    public int Sort { get; set; }
    public bool IsActive { get; set; } = true;
}

public enum RequestStatus { Yeni, Arandi, TeklifVerildi, IseDonustu, Kapandi }

/** Siteden gelen teklif / servis talebi */
public class ContactRequest
{
    public int Id { get; set; }
    [MaxLength(100)] public string Name { get; set; } = "";
    [MaxLength(30)] public string Phone { get; set; } = "";
    [MaxLength(120)] public string? Email { get; set; }
    [MaxLength(150)] public string? ServiceName { get; set; }
    [MaxLength(3000)] public string? Message { get; set; }
    public bool IsUrgent { get; set; }
    public RequestStatus Status { get; set; } = RequestStatus.Yeni;
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public int? JobId { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    [MaxLength(60)] public string? Ip { get; set; }
}

/* =====================================================================
 *  Müşteriler (CRM)
 * ===================================================================== */
public enum CustomerType { Bireysel, Kurumsal }

public class Customer
{
    public int Id { get; set; }
    [MaxLength(150), Required] public string Name { get; set; } = "";
    public CustomerType Type { get; set; } = CustomerType.Bireysel;
    [MaxLength(30)] public string? Phone { get; set; }
    [MaxLength(120)] public string? Email { get; set; }
    [MaxLength(300)] public string? Address { get; set; }
    [MaxLength(80)] public string? District { get; set; }
    [MaxLength(20)] public string? TaxNumber { get; set; }
    [MaxLength(80)] public string? TaxOffice { get; set; }
    [MaxLength(2000)] public string? Notes { get; set; }
    public DateOnly? ContractRenewal { get; set; }   // bakım sözleşmesi yenileme
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public List<Job> Jobs { get; set; } = [];
    public List<Quote> Quotes { get; set; } = [];
    public List<CustomerEquipment> Equipment { get; set; } = [];
}

/** Müşteride kayıtlı ekipman: pano, jeneratör, kompanzasyon, paratoner… */
public class CustomerEquipment
{
    public int Id { get; set; }
    public int CustomerId { get; set; }
    public Customer? Customer { get; set; }
    [MaxLength(120), Required] public string Name { get; set; } = "";
    public int? Year { get; set; }
    public DateOnly? NextMaintenance { get; set; }
    [MaxLength(300)] public string? Note { get; set; }
}

/* =====================================================================
 *  İş emirleri
 * ===================================================================== */
public enum JobType { Tesisat, Ariza, Pano, Aydinlatma, Topraklama, ZayifAkim, SarjIstasyonu, Olcum, Bakim, Diger }
public enum JobStatus { Bekliyor, Planlandi, Yolda, Sahada, Tamamlandi, Iptal }
public enum JobPriority { Normal, Acil }

public class Job
{
    public int Id { get; set; }
    [MaxLength(20)] public string No { get; set; } = "";
    [MaxLength(150), Required] public string Title { get; set; } = "";
    public JobType Type { get; set; } = JobType.Tesisat;
    public JobStatus Status { get; set; } = JobStatus.Bekliyor;
    public JobPriority Priority { get; set; } = JobPriority.Normal;

    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    [MaxLength(300)] public string? Address { get; set; }
    [MaxLength(30)] public string? ContactPhone { get; set; }

    [MaxLength(450)] public string? TechnicianId { get; set; }
    public AppUser? Technician { get; set; }

    public DateTime? ScheduledStart { get; set; }    // UTC
    public int DurationMinutes { get; set; } = 120;
    [MaxLength(4000)] public string? Description { get; set; }

    public decimal LaborHours { get; set; }
    public decimal LaborRate { get; set; }            // saatlik işçilik (₺, KDV hariç)
    public decimal LaborCostRate { get; set; }        // saatlik işçilik maliyeti (kârlılık için)
    public decimal VatRate { get; set; } = 20;
    public decimal PaidAmount { get; set; }

    public string? SignatureDataUrl { get; set; }     // müşteri imzası (PNG data URL)
    [MaxLength(100)] public string? SignedBy { get; set; }
    public DateTime? StartedAt { get; set; }
    public DateTime? CompletedAt { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public int? QuoteId { get; set; }

    public List<JobChecklistItem> Checklist { get; set; } = [];
    public List<JobMaterial> Materials { get; set; } = [];
    public List<JobPhoto> Photos { get; set; } = [];
    public List<Measurement> Measurements { get; set; } = [];

    [NotMapped] public decimal MaterialTotal => Materials.Sum(m => m.Qty * m.UnitPrice);
    [NotMapped] public decimal MaterialCost => Materials.Sum(m => m.Qty * m.UnitCost);
    [NotMapped] public decimal LaborTotal => LaborHours * LaborRate;
    [NotMapped] public decimal SubTotal => MaterialTotal + LaborTotal;
    [NotMapped] public decimal VatAmount => Math.Round(SubTotal * VatRate / 100m, 2);
    [NotMapped] public decimal GrandTotal => SubTotal + VatAmount;
    [NotMapped] public decimal Cost => MaterialCost + LaborHours * LaborCostRate;
    [NotMapped] public DateTime? ScheduledEnd => ScheduledStart?.AddMinutes(DurationMinutes);
}

public class JobChecklistItem
{
    public int Id { get; set; }
    public int JobId { get; set; }
    public Job? Job { get; set; }
    [MaxLength(200), Required] public string Text { get; set; } = "";
    public bool IsSafety { get; set; }      // güvenlik adımı: atlanamaz
    public bool Done { get; set; }
    public DateTime? DoneAt { get; set; }
    public int Sort { get; set; }
}

public class JobMaterial
{
    public int Id { get; set; }
    public int JobId { get; set; }
    public Job? Job { get; set; }
    public int? ProductId { get; set; }
    public Product? Product { get; set; }
    public int? LocationId { get; set; }    // stoktan düşüldüğü yer
    [MaxLength(200), Required] public string Name { get; set; } = "";
    public decimal Qty { get; set; }
    [MaxLength(20)] public string Unit { get; set; } = "adet";
    public decimal UnitPrice { get; set; }
    public decimal UnitCost { get; set; }
}

public enum PhotoKind { Oncesi, Sonrasi, Diger }

public class JobPhoto
{
    public int Id { get; set; }
    public int JobId { get; set; }
    public Job? Job { get; set; }
    [MaxLength(300)] public string Path { get; set; } = "";
    public PhotoKind Kind { get; set; } = PhotoKind.Diger;
    [MaxLength(200)] public string? Caption { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

/* =====================================================================
 *  Ölçümler (topraklama, izolasyon, RCD, paratoner)
 * ===================================================================== */
public enum MeasurementType { Topraklama, Izolasyon, Rcd, Paratoner }

public class Measurement
{
    public int Id { get; set; }
    public int? JobId { get; set; }
    public Job? Job { get; set; }
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    public MeasurementType Type { get; set; }
    public decimal Value { get; set; }
    [MaxLength(200)] public string? Point { get; set; }   // ölçüm noktası / devre
    public DateOnly MeasuredAt { get; set; } = DateOnly.FromDateTime(DateTime.UtcNow);
    public DateOnly? NextDue { get; set; }                 // bir sonraki periyodik ölçüm
    [MaxLength(450)] public string? MeasuredById { get; set; }
    public AppUser? MeasuredBy { get; set; }
    [MaxLength(500)] public string? Note { get; set; }

    [NotMapped] public bool IsOk => MeasurementRules.IsOk(Type, Value);
}

public static class MeasurementRules
{
    public static string Unit(MeasurementType t) => t switch
    {
        MeasurementType.Topraklama => "Ω",
        MeasurementType.Paratoner => "Ω",
        MeasurementType.Izolasyon => "MΩ",
        MeasurementType.Rcd => "ms",
        _ => "",
    };
    public static string Limit(MeasurementType t) => t switch
    {
        MeasurementType.Topraklama => "≤ 10 Ω",
        MeasurementType.Paratoner => "≤ 10 Ω",
        MeasurementType.Izolasyon => "≥ 1 MΩ",
        MeasurementType.Rcd => "≤ 300 ms",
        _ => "",
    };
    public static bool IsOk(MeasurementType t, decimal v) => t switch
    {
        MeasurementType.Topraklama or MeasurementType.Paratoner => v <= 10m,
        MeasurementType.Izolasyon => v >= 1m,
        MeasurementType.Rcd => v <= 300m,
        _ => true,
    };
}

/* =====================================================================
 *  Teklifler
 * ===================================================================== */
public enum QuoteStatus { Taslak, Gonderildi, Kabul, Red, IseDonustu }

public class Quote
{
    public int Id { get; set; }
    [MaxLength(20)] public string No { get; set; } = "";
    [MaxLength(150), Required] public string Title { get; set; } = "";
    public int? CustomerId { get; set; }
    public Customer? Customer { get; set; }
    [MaxLength(150)] public string? CustomerName { get; set; }
    [MaxLength(30)] public string? CustomerPhone { get; set; }
    [MaxLength(300)] public string? Address { get; set; }
    public DateOnly? ValidUntil { get; set; }
    [MaxLength(200)] public string? PaymentTerms { get; set; }
    public decimal VatRate { get; set; } = 20;
    [MaxLength(3000)] public string? Notes { get; set; }
    public QuoteStatus Status { get; set; } = QuoteStatus.Taslak;
    public bool IsTemplate { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? SentAt { get; set; }
    public int? JobId { get; set; }

    public List<QuoteItem> Items { get; set; } = [];

    [NotMapped] public decimal SubTotal => Items.Sum(i => i.Qty * i.UnitPrice);
    [NotMapped] public decimal Cost => Items.Sum(i => i.Qty * i.UnitCost);
    [NotMapped] public decimal VatAmount => Math.Round(SubTotal * VatRate / 100m, 2);
    [NotMapped] public decimal GrandTotal => SubTotal + VatAmount;
    [NotMapped] public decimal Profit => SubTotal - Cost;
    [NotMapped] public decimal MarginPercent => SubTotal == 0 ? 0 : Math.Round(Profit / SubTotal * 100m, 1);
    [NotMapped] public string DisplayCustomer => Customer?.Name ?? CustomerName ?? "—";
}

public class QuoteItem
{
    public int Id { get; set; }
    public int QuoteId { get; set; }
    public Quote? Quote { get; set; }
    public int? ProductId { get; set; }
    [MaxLength(250), Required] public string Description { get; set; } = "";
    public decimal Qty { get; set; } = 1;
    [MaxLength(20)] public string Unit { get; set; } = "adet";
    public decimal UnitPrice { get; set; }
    public decimal UnitCost { get; set; }
    public int Sort { get; set; }
}

/* =====================================================================
 *  Stok
 * ===================================================================== */
public enum LocationKind { Depo, Arac }

public class StockLocation
{
    public int Id { get; set; }
    [MaxLength(100), Required] public string Name { get; set; } = "";
    public LocationKind Kind { get; set; } = LocationKind.Depo;
    [MaxLength(20)] public string? Plate { get; set; }
    [MaxLength(100)] public string? Vehicle { get; set; }
    [MaxLength(450)] public string? AssignedUserId { get; set; }
    public AppUser? AssignedUser { get; set; }
    public bool IsActive { get; set; } = true;
    public int Sort { get; set; }
}

public class Product
{
    public int Id { get; set; }
    [MaxLength(64)] public string? Barcode { get; set; }
    [MaxLength(200), Required] public string Name { get; set; } = "";
    [MaxLength(100)] public string? Brand { get; set; }
    [MaxLength(100)] public string? Category { get; set; }
    [MaxLength(20)] public string Unit { get; set; } = "adet";
    public decimal MinStock { get; set; }
    public decimal? BuyPrice { get; set; }
    public decimal? SellPrice { get; set; }
    [MaxLength(100)] public string? Shelf { get; set; }
    [MaxLength(1000)] public string? Note { get; set; }
    public bool IsActive { get; set; } = true;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public List<StockLevel> Levels { get; set; } = [];

    [NotMapped] public decimal TotalStock => Levels.Sum(l => l.Qty);
}

public class StockLevel
{
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int LocationId { get; set; }
    public StockLocation? Location { get; set; }
    public decimal Qty { get; set; }
    public decimal? MinQty { get; set; }   // araç bazlı kritik seviye (boşsa ürün geneli)
    public uint Version { get; set; }      // PostgreSQL xmin: eşzamanlı güncelleme koruması
}

public enum MovementType { Giris, Cikis, Sayim, Transfer }

public class StockMovement
{
    public long Id { get; set; }
    public int ProductId { get; set; }
    public Product? Product { get; set; }
    public int LocationId { get; set; }
    public StockLocation? Location { get; set; }
    public MovementType Type { get; set; }
    public decimal Qty { get; set; }          // giriş +, çıkış −, sayımda yeni değer
    public decimal QtyAfter { get; set; }
    [MaxLength(300)] public string? Note { get; set; }
    public int? JobId { get; set; }
    public Job? Job { get; set; }
    [MaxLength(450)] public string? UserId { get; set; }
    public AppUser? User { get; set; }
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}
