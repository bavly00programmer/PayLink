using Microsoft.EntityFrameworkCore;
using PayLink.Modules.BillerCatalog.Domain.Billers;

namespace PayLink.Modules.BillerCatalog.Infrastructure.Persistence;

public sealed class BillerCatalogDbContext(DbContextOptions<BillerCatalogDbContext> options) : DbContext(options)
{
    public DbSet<Biller> Billers => Set<Biller>();
    public DbSet<BillerService> BillerServices => Set<BillerService>();
    public DbSet<RequiredInputField> RequiredInputFields => Set<RequiredInputField>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("billercatalog");

        modelBuilder.Entity<Biller>(biller =>
        {
            biller.ToTable("billers");
            biller.HasKey(b => b.Id);
            biller.Property(b => b.Code).HasMaxLength(64).IsRequired();
            biller.Property(b => b.Name).HasMaxLength(128).IsRequired();
            biller.Property(b => b.IsActive).IsRequired();
            biller.HasIndex(b => b.Code).IsUnique();

            biller.HasMany(b => b.Services)
                .WithOne()
                .HasForeignKey(s => s.BillerId)
                .OnDelete(DeleteBehavior.Cascade);
            biller.Navigation(b => b.Services).UsePropertyAccessMode(PropertyAccessMode.Field);

            biller.HasData(
                new { Id = 1, Code = "ELECTROCO", Name = "ElectroCo", IsActive = true },
                new { Id = 2, Code = "AQUACO", Name = "AquaCo", IsActive = true },
                new { Id = 3, Code = "TOPUPNET", Name = "TopUpNet", IsActive = true },
                new { Id = 4, Code = "NETCO", Name = "NetCo", IsActive = true });
        });

        modelBuilder.Entity<BillerService>(service =>
        {
            service.ToTable("biller_services");
            service.HasKey(s => s.Id);
            service.Property(s => s.Code).HasMaxLength(64).IsRequired();
            service.Property(s => s.Name).HasMaxLength(128).IsRequired();
            service.Property(s => s.FeeCategory).HasConversion<string>().HasMaxLength(32).IsRequired();
            service.Property(s => s.IntegrationMode).HasConversion<string>().HasMaxLength(32).IsRequired();
            service.Property(s => s.MinAmount).HasPrecision(18, 2);
            service.Property(s => s.MaxAmount).HasPrecision(18, 2);
            service.Property(s => s.IsActive).IsRequired();
            service.HasIndex(s => s.Code).IsUnique();

            service.HasMany(s => s.RequiredInputFields)
                .WithOne()
                .HasForeignKey(f => f.BillerServiceId)
                .OnDelete(DeleteBehavior.Cascade);
            service.Navigation(s => s.RequiredInputFields).UsePropertyAccessMode(PropertyAccessMode.Field);

            service.HasData(
                new { Id = 1, BillerId = 1, Code = "ELECTRO_BILL", Name = "Electricity Bill", FeeCategory = ServiceFeeCategory.Electricity, IntegrationMode = BillerIntegrationMode.LiveSync, MinAmount = 10.00m, MaxAmount = 10000.00m, IsActive = true },
                new { Id = 2, BillerId = 2, Code = "AQUA_BILL", Name = "Water Bill", FeeCategory = ServiceFeeCategory.Water, IntegrationMode = BillerIntegrationMode.LiveSync, MinAmount = 10.00m, MaxAmount = 10000.00m, IsActive = true },
                new { Id = 3, BillerId = 3, Code = "TOPUP_MOBILE", Name = "Mobile Top-Up", FeeCategory = ServiceFeeCategory.MobileTopUp, IntegrationMode = BillerIntegrationMode.LiveAsync, MinAmount = 5.00m, MaxAmount = 1000.00m, IsActive = true },
                new { Id = 4, BillerId = 4, Code = "NETCO_BILL", Name = "Internet Bill", FeeCategory = ServiceFeeCategory.Internet, IntegrationMode = BillerIntegrationMode.Batch, MinAmount = 20.00m, MaxAmount = 5000.00m, IsActive = true });
        });

        modelBuilder.Entity<RequiredInputField>(field =>
        {
            field.ToTable("required_input_fields");
            field.HasKey(f => f.Id);
            field.Property(f => f.FieldName).HasMaxLength(64).IsRequired();
            field.Property(f => f.DisplayName).HasMaxLength(128).IsRequired();
            field.Property(f => f.DataType).HasMaxLength(32).IsRequired();
            field.Property(f => f.IsRequired).IsRequired();
            field.HasIndex(f => new { f.BillerServiceId, f.FieldName }).IsUnique();

            field.HasData(
                new { Id = 1, BillerServiceId = 1, FieldName = "MeterNumber", DisplayName = "Meter Number", DataType = "string", IsRequired = true },
                new { Id = 2, BillerServiceId = 2, FieldName = "AccountNumber", DisplayName = "Account Number", DataType = "string", IsRequired = true },
                new { Id = 3, BillerServiceId = 3, FieldName = "MobileNumber", DisplayName = "Mobile Number", DataType = "phone", IsRequired = true },
                new { Id = 4, BillerServiceId = 4, FieldName = "AccountNumber", DisplayName = "Account Number", DataType = "string", IsRequired = true });
        });

        base.OnModelCreating(modelBuilder);
    }
}
