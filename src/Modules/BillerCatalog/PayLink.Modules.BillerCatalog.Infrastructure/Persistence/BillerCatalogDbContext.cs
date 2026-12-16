using Microsoft.EntityFrameworkCore;

namespace PayLink.Modules.BillerCatalog.Infrastructure.Persistence;

public sealed class BillerCatalogDbContext(DbContextOptions<BillerCatalogDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("billercatalog");
        base.OnModelCreating(modelBuilder);
    }
}
