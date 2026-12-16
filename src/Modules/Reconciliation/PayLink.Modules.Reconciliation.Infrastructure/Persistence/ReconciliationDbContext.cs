using Microsoft.EntityFrameworkCore;

namespace PayLink.Modules.Reconciliation.Infrastructure.Persistence;

public sealed class ReconciliationDbContext(DbContextOptions<ReconciliationDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("reconciliation");
        base.OnModelCreating(modelBuilder);
    }
}
