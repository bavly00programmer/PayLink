using Microsoft.EntityFrameworkCore;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

public sealed class PaymentProcessingDbContext(DbContextOptions<PaymentProcessingDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("paymentprocessing");
        base.OnModelCreating(modelBuilder);
    }
}
