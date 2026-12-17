using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;

namespace PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FeesAndCommissionsDbContext))]
public sealed class FeesAndCommissionsDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
#pragma warning disable 612, 618
        modelBuilder.HasDefaultSchema("feesandcommissions").HasAnnotation("ProductVersion", "10.0.16");
        modelBuilder.Entity("PayLink.Modules.FeesAndCommissions.Domain.Promotions.Promotion", b =>
        {
            b.Property<Guid>("Id").HasColumnType("uniqueidentifier");
            b.Property<int>("BillerServiceId").HasColumnType("int");
            b.Property<DateTimeOffset>("EndsAt").HasColumnType("datetimeoffset");
            b.Property<bool>("IsEnabled").HasColumnType("bit");
            b.Property<string>("Name").IsRequired().HasMaxLength(120).HasColumnType("nvarchar(120)");
            b.Property<DateTimeOffset>("StartsAt").HasColumnType("datetimeoffset");
            b.HasKey("Id");
            b.HasIndex("BillerServiceId", "IsEnabled", "StartsAt", "EndsAt");
            b.ToTable("promotions", "feesandcommissions");
        });
        modelBuilder.Entity("PayLink.Modules.FeesAndCommissions.Domain.Commissions.AgentCommission", b =>
        {
            b.Property<Guid>("Id").HasColumnType("uniqueidentifier");
            b.Property<decimal>("Amount").HasPrecision(18, 2).HasColumnType("decimal(18,2)");
            b.Property<string>("AgentId").IsRequired().HasMaxLength(64).HasColumnType("nvarchar(64)");
            b.Property<string>("DecisionReason").HasMaxLength(250).HasColumnType("nvarchar(250)");
            b.Property<string>("PaymentReference").IsRequired().HasMaxLength(64).HasColumnType("nvarchar(64)");
            b.Property<decimal>("ServiceFee").HasPrecision(18, 2).HasColumnType("decimal(18,2)");
            b.Property<string>("Status").IsRequired().HasMaxLength(32).HasColumnType("nvarchar(32)");
            b.Property<DateTimeOffset>("UpdatedAt").HasColumnType("datetimeoffset");
            b.HasKey("Id");
            b.HasIndex("AgentId", "UpdatedAt");
            b.HasIndex("PaymentReference").IsUnique();
            b.ToTable("agent_commissions", "feesandcommissions");
        });
#pragma warning restore 612, 618
    }
}
