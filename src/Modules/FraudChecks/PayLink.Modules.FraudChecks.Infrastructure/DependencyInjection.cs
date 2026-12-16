using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Modules.FraudChecks.Application;
using PayLink.Modules.FraudChecks.Domain.Rules;
using PayLink.Modules.FraudChecks.Infrastructure.Persistence;
namespace PayLink.Modules.FraudChecks.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddFraudChecksModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("PayLink") ?? throw new InvalidOperationException("Connection string 'PayLink' is required.");
        services.AddDbContext<FraudChecksDbContext>(options => options.UseSqlServer(connection, sql => sql.MigrationsAssembly(typeof(DependencyInjection).Assembly.FullName)));

        var fraudOptions = configuration.GetSection("FraudChecks").Get<FraudOptions>() ?? new FraudOptions();
        services.AddSingleton(fraudOptions);
        services.AddSingleton<IFraudCheckService, FraudCheckService>();

        return services;
    }
}