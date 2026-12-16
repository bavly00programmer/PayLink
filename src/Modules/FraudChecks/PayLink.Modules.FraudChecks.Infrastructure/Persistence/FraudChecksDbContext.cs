using Microsoft.EntityFrameworkCore;

namespace PayLink.Modules.FraudChecks.Infrastructure.Persistence;

public sealed class FraudChecksDbContext(DbContextOptions<FraudChecksDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("fraudchecks");
        base.OnModelCreating(modelBuilder);
    }
}
