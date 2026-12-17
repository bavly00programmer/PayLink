using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PayLink.Modules.BillerCatalog.Infrastructure.Persistence;

public sealed class BillerCatalogDbContextFactory : IDesignTimeDbContextFactory<BillerCatalogDbContext>
{
    public BillerCatalogDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<BillerCatalogDbContext>()
            .UseSqlServer(
                "Server=(localdb)\\mssqllocaldb;Database=PayLinkDesignTime;Trusted_Connection=True;",
                sql =>
                {
                    sql.MigrationsAssembly(typeof(BillerCatalogDbContextFactory).Assembly.FullName);
                    sql.MigrationsHistoryTable("__EFMigrationsHistory", "billercatalog");
                })
            .Options;

        return new BillerCatalogDbContext(options);
    }
}
