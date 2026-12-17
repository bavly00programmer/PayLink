using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace PayLink.Modules.Notifications.Infrastructure.Persistence;

public sealed class NotificationsDbContextFactory : IDesignTimeDbContextFactory<NotificationsDbContext>
{
    public NotificationsDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseSqlServer(
                "Server=(localdb)\\mssqllocaldb;Database=PayLinkDesignTime;Trusted_Connection=True;",
                sql =>
                {
                    sql.MigrationsAssembly(typeof(NotificationsDbContextFactory).Assembly.FullName);
                    sql.MigrationsHistoryTable("__EFMigrationsHistory", "notifications");
                })
            .Options;

        return new NotificationsDbContext(options);
    }
}
