using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Modules.FeesAndCommissions.Application.Contracts;
using PayLink.Modules.FeesAndCommissions.Application.Services;
using PayLink.Modules.FeesAndCommissions.Domain.Fees;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
namespace PayLink.Modules.FeesAndCommissions.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddFeesAndCommissionsModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("PayLink") ?? throw new InvalidOperationException("Connection string 'PayLink' is required.");
        services.AddDbContext<FeesAndCommissionsDbContext>(options => options.UseSqlServer(connection, sql => sql.MigrationsAssembly(typeof(DependencyInjection).Assembly.FullName)));

        var feeOptions = configuration.GetSection(FeesAndCommissionsOptions.SectionName).Get<FeesAndCommissionsOptions>()
            ?? new FeesAndCommissionsOptions();
        services.Configure<FeesAndCommissionsOptions>(configuration.GetSection(FeesAndCommissionsOptions.SectionName));
        services.AddSingleton(feeOptions);

        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton<IServiceFeeStrategy, ElectricityFeeStrategy>();
        services.AddSingleton<IServiceFeeStrategy, WaterFeeStrategy>();
        services.AddSingleton<IServiceFeeStrategy, MobileTopUpFeeStrategy>();
        services.AddSingleton<IServiceFeeStrategy, InternetFeeStrategy>();
        services.AddSingleton<ServiceFeeStrategyResolver>();
        services.AddScoped<EfFeesAndCommissionsRepository>();
        services.AddScoped<IPromotionRepository>(sp => sp.GetRequiredService<EfFeesAndCommissionsRepository>());
        services.AddScoped<IAgentCommissionRepository>(sp => sp.GetRequiredService<EfFeesAndCommissionsRepository>());
        services.AddScoped<IAgentCommissionAnalyticsReader>(sp => sp.GetRequiredService<EfFeesAndCommissionsRepository>());
        services.AddScoped<IFeesAndCommissionsService, FeesAndCommissionsService>();

        return services;
    }
}
