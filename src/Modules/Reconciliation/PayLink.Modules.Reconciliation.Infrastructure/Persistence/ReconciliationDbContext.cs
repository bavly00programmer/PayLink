using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Reconciliation.Domain.Reconciliation;

namespace PayLink.Modules.Reconciliation.Infrastructure.Persistence;

public sealed class ReconciliationDbContext(DbContextOptions<ReconciliationDbContext> options) : DbContext(options)
{
    public DbSet<SettlementReport> Reports => Set<SettlementReport>();
    public DbSet<SettlementDiscrepancy> Discrepancies => Set<SettlementDiscrepancy>();
    public DbSet<SettlementJob> Jobs => Set<SettlementJob>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("reconciliation");
        modelBuilder.Entity<SettlementJob>(entity =>
        {
            entity.ToTable("settlement_jobs");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.FileName).HasMaxLength(260).IsRequired();
            entity.Property(x => x.CsvContent).IsRequired();
            entity.Property(x => x.Error).HasMaxLength(256);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.SettlementDate).HasConversion(v => v.ToDateTime(TimeOnly.MinValue), v => DateOnly.FromDateTime(v)).HasColumnType("date");
            entity.HasIndex(x => x.Status);
        });
        modelBuilder.Entity<SettlementReport>(entity =>
        {
            entity.ToTable("settlement_reports");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.FileName).HasMaxLength(260).IsRequired();
            entity.Property(x => x.SettledVolume).HasPrecision(18, 2);
            entity.Property(x => x.SettlementDate).HasConversion(v => v.ToDateTime(TimeOnly.MinValue), v => DateOnly.FromDateTime(v)).HasColumnType("date");
            entity.HasIndex(x => new { x.BillerServiceId, x.SettlementDate });
            entity.HasMany(x => x.Discrepancies).WithOne().HasForeignKey(x => x.ReportId).OnDelete(DeleteBehavior.Cascade);
        });
        modelBuilder.Entity<SettlementDiscrepancy>(entity =>
        {
            entity.ToTable("settlement_discrepancies");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.ExternalPaymentReference).HasMaxLength(64).IsRequired();
            entity.Property(x => x.SettlementAmount).HasPrecision(18, 2);
            entity.Property(x => x.InternalAmount).HasPrecision(18, 2);
            entity.Property(x => x.Category).HasMaxLength(64).IsRequired();
            entity.Property(x => x.InternalStatus).HasMaxLength(32);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
        });
        base.OnModelCreating(modelBuilder);
    }
}
