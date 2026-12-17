using Microsoft.EntityFrameworkCore;
using PayLink.Modules.BillerCatalog.Domain.Entities;

namespace PayLink.Modules.BillerCatalog.Infrastructure.Persistence;

public sealed class BillerCatalogDbContext(DbContextOptions<BillerCatalogDbContext> options) : DbContext(options)
{
    public DbSet<Biller> Billers => Set<Biller>();
    public DbSet<BillerService> BillerServices => Set<BillerService>();
    public DbSet<RequiredInputField> RequiredInputFields => Set<RequiredInputField>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("billercatalog");

        modelBuilder.Entity<Biller>(entity =>
        {
            entity.ToTable("billers");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Code).HasMaxLength(64).IsRequired();
            entity.HasIndex(x => x.Code).IsUnique();
            entity.HasMany(x => x.Services).WithOne().HasForeignKey(x => x.BillerId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Navigation(x => x.Services).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<BillerService>(entity =>
        {
            entity.ToTable("biller_services");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(200).IsRequired();
            entity.Property(x => x.Code).HasMaxLength(64).IsRequired();
            entity.Property(x => x.MinAmount).HasPrecision(18, 2);
            entity.Property(x => x.MaxAmount).HasPrecision(18, 2);
            entity.HasIndex(x => new { x.BillerId, x.Code }).IsUnique();
            entity.HasMany(x => x.RequiredInputFields).WithOne().HasForeignKey(x => x.BillerServiceId)
                .OnDelete(DeleteBehavior.Restrict);
            entity.Navigation(x => x.RequiredInputFields).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<RequiredInputField>(entity =>
        {
            entity.ToTable("required_input_fields");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.FieldName).HasMaxLength(100).IsRequired();
            entity.Property(x => x.DisplayName).HasMaxLength(150).IsRequired();
            entity.Property(x => x.DataType).HasMaxLength(50).IsRequired();
            entity.HasIndex(x => new { x.BillerServiceId, x.FieldName }).IsUnique();
        });

        base.OnModelCreating(modelBuilder);
    }
}
