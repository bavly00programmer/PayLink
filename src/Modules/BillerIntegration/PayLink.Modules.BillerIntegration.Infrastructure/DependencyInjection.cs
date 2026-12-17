using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.AquaCo;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.ElectroCo;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.TopUpNet;
using PayLink.Modules.BillerIntegration.Infrastructure.Callbacks;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;
using PayLink.Modules.BillerIntegration.Infrastructure.Retries;

namespace PayLink.Modules.BillerIntegration.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddBillerIntegrationModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("PayLink") ?? throw new InvalidOperationException("Connection string 'PayLink' is required.");
        services.AddDbContext<BillerIntegrationDbContext>(options =>
            options.UseSqlServer(connection, sql =>
            {
                sql.MigrationsAssembly(typeof(DependencyInjection).Assembly.FullName);
                sql.MigrationsHistoryTable("__EFMigrationsHistory", "billerintegration");
            }));

        services.AddSingleton<BillerCallbackSignatureVerifier>();
        services.AddScoped<BillerCallbackService>();
        services.Configure<BillerRetryOptions>(configuration.GetSection(BillerRetryOptions.SectionName));
        services.AddSingleton<IBillerRetryScheduler, BillerRetryScheduler>();
        services.AddTransient<IBillerRetryCommand, QueryBillerStatusCommand>();
        services.AddScoped<BillerRetryProcessor>();

        if (configuration.GetValue<bool>("Workers:Enabled"))
        {
            services.AddHostedService<BillerRetryWorker>();
        }

        if (configuration.GetValue<bool>("BillerIntegration:UseLiveAdapters"))
        {
            services.Configure<ElectroCoOptions>(configuration.GetSection(ElectroCoOptions.SectionName));
            services.AddHttpClient<ElectroCoV1Adapter>((sp, client) =>
            {
                var opts = sp.GetRequiredService<IOptions<ElectroCoOptions>>().Value;
                client.BaseAddress = new Uri(opts.BaseUrl);
            });

            services.AddTransient<IBillerAdapter>(sp => sp.GetRequiredService<ElectroCoV1Adapter>());
            services.AddTransient<IBillerPaymentStatusReader>(sp => sp.GetRequiredService<ElectroCoV1Adapter>());

            services.Configure<AquaCoOptions>(configuration.GetSection(AquaCoOptions.SectionName));
            services.AddHttpClient<AquaCoAdapter>((sp, client) =>
            {
                var opts = sp.GetRequiredService<IOptions<AquaCoOptions>>().Value;
                client.BaseAddress = new Uri(opts.BaseUrl);
            });

            services.AddTransient<IBillerAdapter>(sp => sp.GetRequiredService<AquaCoAdapter>());

            services.Configure<TopUpNetOptions>(configuration.GetSection(TopUpNetOptions.SectionName));
            services.AddHttpClient<TopUpNetAdapter>((sp, client) =>
            {
                var opts = sp.GetRequiredService<IOptions<TopUpNetOptions>>().Value;
                client.BaseAddress = new Uri(opts.BaseUrl);
            });

            services.AddTransient<IBillerAdapter>(sp => sp.GetRequiredService<TopUpNetAdapter>());
            services.AddTransient<IBillerPaymentStatusReader>(sp => sp.GetRequiredService<TopUpNetAdapter>());
            services.AddScoped<IBillerAdapterFactory, BillerAdapterFactory>();
        }

        return services;
    }
}
