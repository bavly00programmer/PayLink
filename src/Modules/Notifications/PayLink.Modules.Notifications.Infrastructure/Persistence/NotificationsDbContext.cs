using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using PayLink.Modules.Notifications.Domain.Notifications;

namespace PayLink.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationsDbContext(DbContextOptions<NotificationsDbContext> options) : DbContext(options)
{
    private static readonly ValueConverter<DateTimeOffset, long> UtcTicksConverter = new(
        v => v.UtcTicks,
        v => new DateTimeOffset(v, TimeSpan.Zero));

    private static readonly ValueConverter<DateTimeOffset?, long?> NullableUtcTicksConverter = new(
        v => v.HasValue ? v.Value.UtcTicks : null,
        v => v.HasValue ? new DateTimeOffset(v.Value, TimeSpan.Zero) : null);

    public DbSet<Notification> Notifications => Set<Notification>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("notifications");

        modelBuilder.Entity<Notification>(entity =>
        {
            entity.ToTable("notifications");
            entity.HasKey(x => x.Id);

            entity.Property(x => x.PaymentReference).HasMaxLength(64).IsRequired();
            entity.Property(x => x.CustomerId).HasMaxLength(128).IsRequired();
            entity.Property(x => x.Channel).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.Recipient).HasMaxLength(256).IsRequired();
            entity.Property(x => x.Subject).HasMaxLength(256).IsRequired();
            entity.Property(x => x.Message).IsRequired();
            entity.Property(x => x.Status).HasConversion<string>().HasMaxLength(32).IsRequired();
            entity.Property(x => x.RetryCount).IsRequired();
            entity.Property(x => x.NextRetryAt).HasConversion(NullableUtcTicksConverter);
            entity.Property(x => x.SentAt).HasConversion(NullableUtcTicksConverter);
            entity.Property(x => x.CreatedAt).HasConversion(UtcTicksConverter).IsRequired();
            entity.Property(x => x.UpdatedAt).HasConversion(NullableUtcTicksConverter);
            entity.Property(x => x.LastError).HasMaxLength(1024);

            entity.HasIndex(x => new { x.PaymentReference, x.Channel }).IsUnique();
            entity.HasIndex(x => new { x.Status, x.NextRetryAt });
        });

        base.OnModelCreating(modelBuilder);
    }
}
