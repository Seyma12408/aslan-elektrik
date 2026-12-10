using AslanElektrik.Web.Models;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace AslanElektrik.Web.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<AppUser>(options)
{
    public DbSet<StaffDocument> StaffDocuments => Set<StaffDocument>();
    public DbSet<SiteSetting> SiteSettings => Set<SiteSetting>();
    public DbSet<SiteService> SiteServices => Set<SiteService>();
    public DbSet<SiteProject> SiteProjects => Set<SiteProject>();
    public DbSet<Testimonial> Testimonials => Set<Testimonial>();
    public DbSet<ContactRequest> ContactRequests => Set<ContactRequest>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<CustomerEquipment> CustomerEquipment => Set<CustomerEquipment>();
    public DbSet<Job> Jobs => Set<Job>();
    public DbSet<JobChecklistItem> JobChecklistItems => Set<JobChecklistItem>();
    public DbSet<JobMaterial> JobMaterials => Set<JobMaterial>();
    public DbSet<JobPhoto> JobPhotos => Set<JobPhoto>();
    public DbSet<Measurement> Measurements => Set<Measurement>();
    public DbSet<Quote> Quotes => Set<Quote>();
    public DbSet<QuoteItem> QuoteItems => Set<QuoteItem>();
    public DbSet<StockLocation> StockLocations => Set<StockLocation>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<StockLevel> StockLevels => Set<StockLevel>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();

    protected override void ConfigureConventions(ModelConfigurationBuilder b)
    {
        // Enum'lar veritabanında okunabilir metin olarak tutulur
        b.Properties<Enum>().HaveConversion<string>().HaveMaxLength(30);
        b.Properties<decimal>().HavePrecision(14, 3);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<SiteService>().HasIndex(x => x.Slug).IsUnique();
        b.Entity<Job>().HasIndex(x => x.No).IsUnique();
        b.Entity<Job>().HasIndex(x => x.ScheduledStart);
        b.Entity<Job>().HasIndex(x => x.Status);
        b.Entity<Job>().HasOne(x => x.Technician).WithMany().HasForeignKey(x => x.TechnicianId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Job>().HasOne(x => x.Customer).WithMany(c => c.Jobs).HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Quote>().HasIndex(x => x.No).IsUnique();
        b.Entity<Quote>().HasOne(x => x.Customer).WithMany(c => c.Quotes).HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Customer>().HasIndex(x => x.Name);
        b.Entity<Customer>().HasIndex(x => x.Phone);
        b.Entity<ContactRequest>().HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Measurement>().HasOne(x => x.Job).WithMany(j => j.Measurements).HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
        b.Entity<Measurement>().HasOne(x => x.Customer).WithMany().HasForeignKey(x => x.CustomerId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<Measurement>().HasOne(x => x.MeasuredBy).WithMany().HasForeignKey(x => x.MeasuredById).OnDelete(DeleteBehavior.SetNull);
        b.Entity<JobMaterial>().HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.SetNull);

        b.Entity<Product>().HasIndex(x => x.Barcode).IsUnique();
        b.Entity<Product>().HasIndex(x => x.Name);
        b.Entity<StockLevel>().HasKey(x => new { x.ProductId, x.LocationId });
        b.Entity<StockLevel>().Property(x => x.Version).IsRowVersion();
        b.Entity<StockLocation>().HasOne(x => x.AssignedUser).WithMany().HasForeignKey(x => x.AssignedUserId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<StockMovement>().HasIndex(x => new { x.ProductId, x.CreatedAt });
        b.Entity<StockMovement>().HasIndex(x => x.CreatedAt);
        b.Entity<StockMovement>().HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<StockMovement>().HasOne(x => x.Job).WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.SetNull);
        b.Entity<StockMovement>().HasOne(x => x.Location).WithMany().HasForeignKey(x => x.LocationId).OnDelete(DeleteBehavior.Restrict);
        b.Entity<StaffDocument>().HasOne(x => x.User).WithMany(u => u.Documents).HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
    }
}
