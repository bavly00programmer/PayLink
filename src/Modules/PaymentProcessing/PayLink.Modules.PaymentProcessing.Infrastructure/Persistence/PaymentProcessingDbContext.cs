using Microsoft.EntityFrameworkCore;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

public sealed class PaymentProcessingDbContext(DbContextOptions<PaymentProcessingDbContext> options) : DbContext(options)
{
    public DbSet<PaymentRecord> Payments => Set<PaymentRecord>();
    public DbSet<PaymentHistoryRecord> PaymentHistory => Set<PaymentHistoryRecord>();
    public DbSet<RefundRequest> RefundRequests => Set<RefundRequest>();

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
            payment.Property(p => p.AgentId).HasMaxLength(64);
            payment.Property(p => p.FailureReason).HasMaxLength(512);
            payment.Property(p => p.BillAmount).HasPrecision(18, 2);
            payment.Property(p => p.FeeAmount).HasPrecision(18, 2);
            payment.Property(p => p.Status).HasConversion<string>().HasMaxLength(32).IsConcurrencyToken();

            // Stored as UTC ticks so date comparisons translate to SQL on every provider.
            payment.Property(p => p.CreatedAt)
                .HasConversion(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));

            // The database-level guarantee behind idempotency: one payment per (customer, key).
            payment.HasIndex(p => new { p.CustomerId, p.IdempotencyKey }).IsUnique();
            payment.HasIndex(p => p.Reference).IsUnique();

            // Speeds up the daily-total and velocity lookups used by fraud screening.
            payment.HasIndex(p => new { p.CustomerId, p.CreatedAt });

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

        modelBuilder.Entity<RefundRequest>(refund =>
        {
            refund.ToTable("refund_requests");
            refund.HasKey(x => x.Id);
            refund.Property(x => x.PaymentReference).HasMaxLength(64).IsRequired();
            refund.Property(x => x.CustomerId).HasMaxLength(450).IsRequired();
            refund.Property(x => x.Amount).HasPrecision(18, 2);
            refund.Property(x => x.DisputeReason).HasMaxLength(2000).IsRequired();
            refund.Property(x => x.Status).HasConversion<string>().HasMaxLength(32);
            refund.Property(x => x.ApprovedBy).HasMaxLength(450);
            refund.Property(x => x.ApprovalRationale).HasMaxLength(2000);
            refund.Property(x => x.RejectedBy).HasMaxLength(450);
            refund.Property(x => x.RejectionRationale).HasMaxLength(2000);
            refund.HasIndex(x => x.PaymentReference)
                .IsUnique()
                .HasFilter("Status IN ('PendingApproval', 'Approved')");
        });

        base.OnModelCreating(modelBuilder);
    }
}
