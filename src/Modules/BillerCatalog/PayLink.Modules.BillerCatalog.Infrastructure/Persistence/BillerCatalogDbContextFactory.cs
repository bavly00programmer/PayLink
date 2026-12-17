using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PayLink.Modules.BillerCatalog.Infrastructure.Persistence;

public sealed class BillerCatalogDbContextFactory : IDesignTimeDbContextFactory<BillerCatalogDbContext>
{
    public BillerCatalogDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__PayLink")
            ?? "Server=(localdb)\\mssqllocaldb;Database=PayLinkDesignTime;Trusted_Connection=True;TrustServerCertificate=True";

        var options = new DbContextOptionsBuilder<BillerCatalogDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsAssembly(typeof(BillerCatalogDbContextFactory).Assembly.FullName))
            .Options;

        return new BillerCatalogDbContext(options);
    }
}
