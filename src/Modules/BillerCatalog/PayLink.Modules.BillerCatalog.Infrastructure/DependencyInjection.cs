using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Modules.Audit.Application.Auditing;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Infrastructure.Persistence;

namespace PayLink.Modules.BillerCatalog.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddBillerCatalogModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("PayLink") ?? throw new InvalidOperationException("Connection string 'PayLink' is required.");
        services.AddDbContext<BillerCatalogDbContext>(options =>
            options.UseSqlServer(connection, sql =>
            {
                sql.MigrationsAssembly(typeof(DependencyInjection).Assembly.FullName);
                sql.MigrationsHistoryTable("__EFMigrationsHistory", "billercatalog");
            })
            .ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning)));

        services.TryAddSingleton(TimeProvider.System);
        services.AddScoped<IBillerCatalogRepository, EfBillerCatalogRepository>();
        services.AddScoped<IBillerCatalogReader, EfBillerCatalogReader>();
        services.AddScoped<IAdminBillerCatalogReader, EfBillerCatalogReader>();
        services.AddScoped<BillerCatalogAdminService>();

        return services;
    }
}
