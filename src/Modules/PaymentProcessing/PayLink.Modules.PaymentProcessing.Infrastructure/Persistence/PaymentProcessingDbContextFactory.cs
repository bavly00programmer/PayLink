using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

// Used by `dotnet ef`. Honor the application's connection string so migrations can be
// applied to the same SQL Server database used by Docker Compose.
public sealed class PaymentProcessingDbContextFactory : IDesignTimeDbContextFactory<PaymentProcessingDbContext>
{
    public PaymentProcessingDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__PayLink")
            ?? "Server=(localdb)\\mssqllocaldb;Database=PayLinkDesignTime;Trusted_Connection=True;TrustServerCertificate=True";

        var options = new DbContextOptionsBuilder<PaymentProcessingDbContext>()
            .UseSqlServer(
                connection,
                sql => sql.MigrationsAssembly(typeof(PaymentProcessingDbContextFactory).Assembly.FullName))
            .Options;

        return new PaymentProcessingDbContext(options);
    }
}
