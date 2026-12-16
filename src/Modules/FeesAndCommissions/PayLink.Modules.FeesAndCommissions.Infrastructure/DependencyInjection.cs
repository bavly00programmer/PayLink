using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
namespace PayLink.Modules.FeesAndCommissions.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddFeesAndCommissionsModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("PayLink") ?? throw new InvalidOperationException("Connection string 'PayLink' is required.");
        services.AddDbContext<FeesAndCommissionsDbContext>(options => options.UseSqlServer(connection, sql => sql.MigrationsAssembly(typeof(DependencyInjection).Assembly.FullName)));

        return services;
    }
}
