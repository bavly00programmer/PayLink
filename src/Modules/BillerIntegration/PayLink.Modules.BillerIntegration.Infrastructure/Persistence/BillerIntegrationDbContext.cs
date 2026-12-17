using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PayLink.Modules.BillerIntegration.Domain.Callbacks;
using PayLink.Modules.BillerIntegration.Domain.Retries;

namespace PayLink.Modules.BillerIntegration.Infrastructure.Persistence;

public sealed class BillerIntegrationDbContext(DbContextOptions<BillerIntegrationDbContext> options) : DbContext(options)
{
    private static readonly ValueConverter<DateTimeOffset, long> UtcTicksConverter = new(
        v => v.UtcTicks,
        v => new DateTimeOffset(v, TimeSpan.Zero));

    public DbSet<BillerCallback> BillerCallbacks => Set<BillerCallback>();
    public DbSet<BillerRetryJob> BillerRetryJobs => Set<BillerRetryJob>();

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

        modelBuilder.Entity<BillerRetryJob>(entity =>
        {
            entity.ToTable("biller_retry_jobs");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.PaymentReference).HasMaxLength(64).IsRequired();
            entity.Property(x => x.BillerCode).HasMaxLength(64).IsRequired();
            entity.Property(x => x.CustomerInputJson).IsRequired();
            entity.Property(x => x.AttemptCount).IsRequired();
            entity.Property(x => x.NextAttemptAt).HasConversion(UtcTicksConverter).IsRequired();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.CreatedAt).IsRequired();
            entity.Property(x => x.LastError).HasMaxLength(1024);

            entity.HasIndex(x => x.PaymentReference).IsUnique();
            entity.HasIndex(x => new { x.Status, x.NextAttemptAt });
        });

        base.OnModelCreating(modelBuilder);
    }
}
