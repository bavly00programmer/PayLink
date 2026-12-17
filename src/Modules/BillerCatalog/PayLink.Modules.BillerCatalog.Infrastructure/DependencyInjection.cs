using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Modules.BillerCatalog.Application.BillerCatalog;
using PayLink.Modules.BillerCatalog.Infrastructure.Persistence;
using PayLink.Modules.BillerCatalog.Infrastructure.Services;

namespace PayLink.Modules.BillerCatalog.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddBillerCatalogModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("PayLink")
            ?? throw new InvalidOperationException("Connection string 'PayLink' is required.");

        services.AddDbContext<BillerCatalogDbContext>(options =>
            options.UseSqlServer(connection, sql =>
                sql.MigrationsAssembly(typeof(DependencyInjection).Assembly.FullName)));

        services.AddScoped<IBillerCatalogService, BillerCatalogService>();
        return services;
    }
}
