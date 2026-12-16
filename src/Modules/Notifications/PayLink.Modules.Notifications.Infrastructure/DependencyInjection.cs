using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Modules.Notifications.Infrastructure.Persistence;
namespace PayLink.Modules.Notifications.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("PayLink") ?? throw new InvalidOperationException("Connection string 'PayLink' is required.");
        services.AddDbContext<NotificationsDbContext>(options => options.UseSqlServer(connection, sql => sql.MigrationsAssembly(typeof(DependencyInjection).Assembly.FullName)));

        return services;
    }
}
