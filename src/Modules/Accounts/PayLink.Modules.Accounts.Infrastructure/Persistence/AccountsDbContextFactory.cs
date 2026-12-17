using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PayLink.Modules.Accounts.Infrastructure.Persistence;

public sealed class AccountsDbContextFactory : IDesignTimeDbContextFactory<AccountsDbContext>
{
    public AccountsDbContext CreateDbContext(string[] args)
    {
        var connection = Environment.GetEnvironmentVariable("ConnectionStrings__PayLink")
            ?? "Server=(localdb)\\mssqllocaldb;Database=PayLinkDesignTime;Trusted_Connection=True;TrustServerCertificate=True";

        var options = new DbContextOptionsBuilder<AccountsDbContext>()
            .UseSqlServer(connection, sql => sql.MigrationsAssembly(typeof(AccountsDbContextFactory).Assembly.FullName))
            .Options;

        return new AccountsDbContext(options);
    }
}
