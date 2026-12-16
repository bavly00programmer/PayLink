using Microsoft.EntityFrameworkCore;

namespace PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;

public sealed class FeesAndCommissionsDbContext(DbContextOptions<FeesAndCommissionsDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("feesandcommissions");
        base.OnModelCreating(modelBuilder);
    }
}
