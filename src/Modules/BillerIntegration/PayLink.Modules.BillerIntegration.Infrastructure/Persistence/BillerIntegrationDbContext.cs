using Microsoft.EntityFrameworkCore;
using PayLink.Modules.BillerIntegration.Domain.Callbacks;

namespace PayLink.Modules.BillerIntegration.Infrastructure.Persistence;

public sealed class BillerIntegrationDbContext(DbContextOptions<BillerIntegrationDbContext> options) : DbContext(options)
{
    public DbSet<BillerCallback> BillerCallbacks => Set<BillerCallback>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("billerintegration");

        modelBuilder.Entity<BillerCallback>(entity =>
        {
            entity.ToTable("biller_callbacks");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.BillerCode).HasMaxLength(64).IsRequired();
            entity.Property(x => x.ExternalEventId).HasMaxLength(128).IsRequired();
            entity.Property(x => x.PaymentReference).HasMaxLength(64).IsRequired();
            entity.Property(x => x.Outcome).HasMaxLength(32).IsRequired();
            entity.Property(x => x.FailureReason).HasMaxLength(512);
            entity.Property(x => x.RawPayload).IsRequired();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.LastError).HasMaxLength(1024);

            entity.HasIndex(x => new { x.BillerCode, x.ExternalEventId }).IsUnique();
        });

        base.OnModelCreating(modelBuilder);
    }
}
