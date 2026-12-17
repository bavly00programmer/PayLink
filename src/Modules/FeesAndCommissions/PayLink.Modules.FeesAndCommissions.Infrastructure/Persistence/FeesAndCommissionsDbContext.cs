using Microsoft.EntityFrameworkCore;
using PayLink.Modules.FeesAndCommissions.Domain.Commissions;
using PayLink.Modules.FeesAndCommissions.Domain.Promotions;

namespace PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;

public sealed class FeesAndCommissionsDbContext(DbContextOptions<FeesAndCommissionsDbContext> options) : DbContext(options)
{
    public DbSet<Promotion> Promotions => Set<Promotion>();
    public DbSet<AgentCommission> AgentCommissions => Set<AgentCommission>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("feesandcommissions");
        modelBuilder.Entity<Promotion>(entity =>
        {
            entity.ToTable("promotions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.Name).HasMaxLength(120).IsRequired();
            entity.HasIndex(x => new { x.BillerServiceId, x.IsEnabled, x.StartsAt, x.EndsAt });
        });
        modelBuilder.Entity<AgentCommission>(entity =>
        {
            entity.ToTable("agent_commissions");
            entity.HasKey(x => x.Id);
            entity.Property(x => x.PaymentReference).HasMaxLength(64).IsRequired();
            entity.Property(x => x.AgentId).HasMaxLength(64).IsRequired();
            entity.Property(x => x.ServiceFee).HasPrecision(18, 2);
            entity.Property(x => x.Amount).HasPrecision(18, 2);
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            entity.Property(x => x.DecisionReason).HasMaxLength(250);
            entity.HasIndex(x => x.PaymentReference).IsUnique();
            entity.HasIndex(x => new { x.AgentId, x.UpdatedAt });
        });
        base.OnModelCreating(modelBuilder);
    }
}
