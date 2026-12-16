using Microsoft.EntityFrameworkCore;

namespace PayLink.Modules.BillerIntegration.Infrastructure.Persistence;

public sealed class BillerIntegrationDbContext(DbContextOptions<BillerIntegrationDbContext> options) : DbContext(options)
{
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema("billerintegration");
        base.OnModelCreating(modelBuilder);
    }
}
