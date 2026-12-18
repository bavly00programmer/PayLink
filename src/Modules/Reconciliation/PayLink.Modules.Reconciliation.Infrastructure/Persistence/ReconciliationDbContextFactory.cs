using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PayLink.Modules.Reconciliation.Infrastructure.Persistence;

public sealed class ReconciliationDbContextFactory : IDesignTimeDbContextFactory<ReconciliationDbContext>
{
    public ReconciliationDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__PayLink")
            ?? "Server=(localdb)\\mssqllocaldb;Database=PayLinkDesignTime;Trusted_Connection=True;TrustServerCertificate=True";
        var options = new DbContextOptionsBuilder<ReconciliationDbContext>()
            .UseSqlServer(connection, sql =>
            {
                sql.MigrationsAssembly(typeof(ReconciliationDbContextFactory).Assembly.FullName);
                sql.MigrationsHistoryTable("__EFMigrationsHistory", "reconciliation");
            })
            .Options;
        return new ReconciliationDbContext(options);
    }
}
