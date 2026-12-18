using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using PayLink.Modules.Audit.Infrastructure.Persistence;

namespace PayLink.Modules.Audit.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AuditDbContext))]
public sealed class AuditDbContextModelSnapshot : ModelSnapshot
{
    protected override void BuildModel(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("audit").HasAnnotation("ProductVersion", "10.0.16");
        SqlServerModelBuilderExtensions.UseIdentityColumns(modelBuilder);
        modelBuilder.Entity<AuditRecord>(entity =>
        {
            entity.Property(x => x.Id).ValueGeneratedOnAdd().HasColumnType("bigint");
            SqlServerPropertyBuilderExtensions.UseIdentityColumn(entity.Property(x => x.Id));
            entity.Property(x => x.ActorId).HasMaxLength(450).HasColumnType("nvarchar(450)");
            entity.Property(x => x.Action).HasMaxLength(128).HasColumnType("nvarchar(128)");
            entity.Property(x => x.EntityType).HasMaxLength(128).HasColumnType("nvarchar(128)");
            entity.Property(x => x.EntityId).HasMaxLength(128).HasColumnType("nvarchar(128)");
            entity.Property(x => x.OccurredAt).HasColumnType("datetimeoffset");
            entity.Property(x => x.Details).HasMaxLength(4000).HasColumnType("nvarchar(4000)");
            entity.HasKey(x => x.Id);
            entity.HasIndex(x => new { x.ActorId, x.OccurredAt });
            entity.HasIndex(x => new { x.EntityType, x.EntityId, x.OccurredAt });
            entity.ToTable("audit_entries", "audit");
        });
    }
}
