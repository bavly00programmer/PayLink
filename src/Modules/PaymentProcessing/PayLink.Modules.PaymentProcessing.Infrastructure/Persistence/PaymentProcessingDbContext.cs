using Microsoft.EntityFrameworkCore;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

public sealed class PaymentProcessingDbContext(DbContextOptions<PaymentProcessingDbContext> options) : DbContext(options)
{
    public DbSet<PaymentRecord> Payments => Set<PaymentRecord>();
    public DbSet<PaymentHistoryRecord> PaymentHistory => Set<PaymentHistoryRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("paymentprocessing");

        modelBuilder.Entity<PaymentRecord>(payment =>
        {
            payment.ToTable("payments");
            payment.HasKey(p => p.Id);
            payment.Property(p => p.Reference).HasMaxLength(64).IsRequired();
            payment.Property(p => p.CustomerId).HasMaxLength(64).IsRequired();
            payment.Property(p => p.IdempotencyKey).HasMaxLength(128).IsRequired();
            payment.Property(p => p.BillAmount).HasPrecision(18, 2);
            payment.Property(p => p.FeeAmount).HasPrecision(18, 2);
            payment.Property(p => p.Status).HasConversion<string>().HasMaxLength(32);

            // The database-level guarantee behind idempotency: one payment per (customer, key).
            payment.HasIndex(p => new { p.CustomerId, p.IdempotencyKey }).IsUnique();
            payment.HasIndex(p => p.Reference).IsUnique();

            payment.HasMany(p => p.History)
                .WithOne()
                .HasForeignKey(h => h.PaymentId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PaymentHistoryRecord>(history =>
        {
            history.ToTable("payment_history");
            history.HasKey(h => h.Id);
            history.Property(h => h.Status).HasConversion<string>().HasMaxLength(32);
        });

        base.OnModelCreating(modelBuilder);
    }
}