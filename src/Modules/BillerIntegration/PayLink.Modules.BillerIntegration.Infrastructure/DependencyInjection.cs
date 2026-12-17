using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.AquaCo;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.ElectroCo;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;

namespace PayLink.Modules.BillerIntegration.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddBillerIntegrationModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("PayLink") ?? throw new InvalidOperationException("Connection string 'PayLink' is required.");
        services.AddDbContext<BillerIntegrationDbContext>(options => options.UseSqlServer(connection, sql => sql.MigrationsAssembly(typeof(DependencyInjection).Assembly.FullName)));

        if (configuration.GetValue<bool>("BillerIntegration:UseLiveAdapters"))
        {
            services.Configure<ElectroCoOptions>(configuration.GetSection(ElectroCoOptions.SectionName));
            services.AddHttpClient<ElectroCoV1Adapter>((sp, client) =>
            {
                var opts = sp.GetRequiredService<IOptions<ElectroCoOptions>>().Value;
                client.BaseAddress = new Uri(opts.BaseUrl);
            });

            services.AddTransient<IBillerAdapter>(sp => sp.GetRequiredService<ElectroCoV1Adapter>());

            services.Configure<AquaCoOptions>(configuration.GetSection(AquaCoOptions.SectionName));
            services.AddHttpClient<AquaCoAdapter>((sp, client) =>
            {
                var opts = sp.GetRequiredService<IOptions<AquaCoOptions>>().Value;
                client.BaseAddress = new Uri(opts.BaseUrl);
            });

            services.AddTransient<IBillerAdapter>(sp => sp.GetRequiredService<AquaCoAdapter>());
            services.AddScoped<IBillerAdapterFactory, BillerAdapterFactory>();
        }

        return services;
    }
}
