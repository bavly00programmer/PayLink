using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;
namespace PayLink.Modules.BillerIntegration.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddBillerIntegrationModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("PayLink") ?? throw new InvalidOperationException("Connection string 'PayLink' is required.");
        services.AddDbContext<BillerIntegrationDbContext>(options => options.UseSqlServer(connection, sql => sql.MigrationsAssembly(typeof(DependencyInjection).Assembly.FullName)));

        return services;
    }
}
