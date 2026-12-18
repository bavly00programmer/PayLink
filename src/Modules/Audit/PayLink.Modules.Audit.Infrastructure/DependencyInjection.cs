using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Modules.Audit.Application.Auditing;
using PayLink.Modules.Audit.Infrastructure.Persistence;
namespace PayLink.Modules.Audit.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddAuditModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("PayLink") ?? throw new InvalidOperationException("Connection string 'PayLink' is required.");
        services.AddDbContext<AuditDbContext>(options => options.UseSqlServer(connection, sql =>
        {
            sql.MigrationsAssembly(typeof(DependencyInjection).Assembly.FullName);
            sql.MigrationsHistoryTable("__EFMigrationsHistory", "audit");
        }).ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning)));
        services.AddScoped<IAuditLogger, EfAuditLogger>();
        services.AddScoped<IAuditReader, EfAuditReader>();

        return services;
    }
}
