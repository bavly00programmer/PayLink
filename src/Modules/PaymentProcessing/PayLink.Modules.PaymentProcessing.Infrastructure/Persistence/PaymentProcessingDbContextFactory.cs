using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

// Used only by `dotnet ef` at design time (no real database connection is opened to create a migration).
public sealed class PaymentProcessingDbContextFactory : IDesignTimeDbContextFactory<PaymentProcessingDbContext>
{
    public PaymentProcessingDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<PaymentProcessingDbContext>()
            .UseSqlServer(
                "Server=(localdb)\\mssqllocaldb;Database=PayLinkDesignTime;Trusted_Connection=True;",
                sql => sql.MigrationsAssembly(typeof(PaymentProcessingDbContextFactory).Assembly.FullName))
            .Options;

        return new PaymentProcessingDbContext(options);
    }
}