using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Modules.Reconciliation.Infrastructure.Persistence;
using PayLink.Modules.Reconciliation.Application.Reconciliation;
namespace PayLink.Modules.Reconciliation.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddReconciliationModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("PayLink") ?? throw new InvalidOperationException("Connection string 'PayLink' is required.");
        services.AddDbContext<ReconciliationDbContext>(options => options.UseSqlServer(connection, sql =>
        {
            sql.MigrationsAssembly(typeof(DependencyInjection).Assembly.FullName);
            sql.MigrationsHistoryTable("__EFMigrationsHistory", "reconciliation");
        }).ConfigureWarnings(w => w.Ignore(Microsoft.EntityFrameworkCore.Diagnostics.RelationalEventId.PendingModelChangesWarning)));
        services.AddScoped<ISettlementReportRepository, EfSettlementReportRepository>();
        services.AddScoped<ReconciliationService>();
        services.AddScoped<ISettlementJobRepository, EfSettlementJobRepository>();
        services.AddScoped<SettlementSubmissionService>();
        services.AddScoped<SettlementJobProcessor>();
        if (configuration.GetValue<bool>("Workers:Enabled")) services.AddHostedService<SettlementObserver>();

        return services;
    }
}
