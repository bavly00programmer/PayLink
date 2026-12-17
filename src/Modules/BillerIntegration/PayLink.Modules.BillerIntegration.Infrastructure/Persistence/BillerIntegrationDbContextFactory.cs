using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PayLink.Modules.BillerIntegration.Infrastructure.Persistence;

public sealed class BillerIntegrationDbContextFactory : IDesignTimeDbContextFactory<BillerIntegrationDbContext>
{
    public BillerIntegrationDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<BillerIntegrationDbContext>()
            .UseSqlServer(
                "Server=(localdb)\\mssqllocaldb;Database=PayLinkDesignTime;Trusted_Connection=True;",
                sql =>
                {
                    sql.MigrationsAssembly(typeof(BillerIntegrationDbContextFactory).Assembly.FullName);
                    sql.MigrationsHistoryTable("__EFMigrationsHistory", "billerintegration");
                })
            .Options;

        return new BillerIntegrationDbContext(options);
    }
}
