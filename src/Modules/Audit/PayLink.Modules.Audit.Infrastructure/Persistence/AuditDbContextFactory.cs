using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PayLink.Modules.Audit.Infrastructure.Persistence;

public sealed class AuditDbContextFactory : IDesignTimeDbContextFactory<AuditDbContext>
{
    public AuditDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__PayLink")
            ?? "Server=(localdb)\\mssqllocaldb;Database=PayLinkDesignTime;Trusted_Connection=True;TrustServerCertificate=True";
        var options = new DbContextOptionsBuilder<AuditDbContext>()
            .UseSqlServer(connection, sql =>
            {
                sql.MigrationsAssembly(typeof(AuditDbContextFactory).Assembly.FullName);
                sql.MigrationsHistoryTable("__EFMigrationsHistory", "audit");
            })
            .Options;
        return new AuditDbContext(options);
    }
}
