using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using PayLink.Modules.Reconciliation.Infrastructure.Persistence;

namespace PayLink.Modules.Reconciliation.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ReconciliationDbContext))]
public sealed class ReconciliationDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("reconciliation").HasAnnotation("ProductVersion", "10.0.16");
        SqlServerModelBuilderExtensions.UseIdentityColumns(modelBuilder);
        modelBuilder.Entity("PayLink.Modules.Reconciliation.Domain.Reconciliation.SettlementJob", entity =>
        {
            entity.Property<Guid>("Id").HasColumnType("uniqueidentifier");
            entity.Property<int>("BillerServiceId").HasColumnType("int");
            entity.Property<string>("CsvContent").IsRequired().HasColumnType("nvarchar(max)");
            entity.Property<string>("Error").HasMaxLength(256).HasColumnType("nvarchar(256)");
            entity.Property<string>("FileName").IsRequired().HasMaxLength(260).HasColumnType("nvarchar(260)");
            entity.Property<Guid?>("ReportId").HasColumnType("uniqueidentifier");
            entity.Property<DateTime>("SettlementDate").HasColumnType("date");
            entity.Property<string>("Status").IsRequired().HasMaxLength(32).HasColumnType("nvarchar(32)");
            entity.Property<DateTimeOffset>("SubmittedAtUtc").HasColumnType("datetimeoffset");
            entity.HasKey("Id");
            entity.HasIndex("Status");
            entity.ToTable("settlement_jobs", "reconciliation");
        });
        modelBuilder.Entity("PayLink.Modules.Reconciliation.Domain.Reconciliation.SettlementReport", entity =>
        {
            entity.Property<Guid>("Id").HasColumnType("uniqueidentifier");
            entity.Property<int>("BillerServiceId").HasColumnType("int");
            entity.Property<string>("FileName").IsRequired().HasMaxLength(260).HasColumnType("nvarchar(260)");
            entity.Property<DateTimeOffset>("ProcessedAtUtc").HasColumnType("datetimeoffset");
            entity.Property<int>("SettlementRecordCount").HasColumnType("int");
            entity.Property<DateTime>("SettlementDate").HasColumnType("date");
            entity.Property<decimal>("SettledVolume").HasPrecision(18, 2).HasColumnType("decimal(18,2)");
            entity.HasKey("Id");
            entity.HasIndex("BillerServiceId", "SettlementDate");
            entity.ToTable("settlement_reports", "reconciliation");
        });
        modelBuilder.Entity("PayLink.Modules.Reconciliation.Domain.Reconciliation.SettlementDiscrepancy", entity =>
        {
            entity.Property<Guid>("Id").HasColumnType("uniqueidentifier");
            entity.Property<string>("Category").IsRequired().HasMaxLength(64).HasColumnType("nvarchar(64)");
            entity.Property<string>("ExternalPaymentReference").IsRequired().HasMaxLength(64).HasColumnType("nvarchar(64)");
            entity.Property<decimal?>("InternalAmount").HasPrecision(18, 2).HasColumnType("decimal(18,2)");
            entity.Property<string>("InternalStatus").HasMaxLength(32).HasColumnType("nvarchar(32)");
            entity.Property<Guid>("ReportId").HasColumnType("uniqueidentifier");
            entity.Property<decimal?>("SettlementAmount").HasPrecision(18, 2).HasColumnType("decimal(18,2)");
            entity.Property<string>("Status").IsRequired().HasMaxLength(32).HasColumnType("nvarchar(32)");
            entity.HasKey("Id");
            entity.HasIndex("ReportId");
            entity.ToTable("settlement_discrepancies", "reconciliation");
        });
        modelBuilder.Entity("PayLink.Modules.Reconciliation.Domain.Reconciliation.SettlementDiscrepancy", entity =>
            entity.HasOne("PayLink.Modules.Reconciliation.Domain.Reconciliation.SettlementReport", null)
                .WithMany("Discrepancies").HasForeignKey("ReportId").OnDelete(DeleteBehavior.Cascade).IsRequired());
        modelBuilder.Entity("PayLink.Modules.Reconciliation.Domain.Reconciliation.SettlementReport", entity =>
            entity.Navigation("Discrepancies"));
    }
}
