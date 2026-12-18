using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Api.Integrations;
using PayLink.BuildingBlocks.Contracts;
using PayLink.BuildingBlocks.InProcess;
using PayLink.Modules.Accounts.Infrastructure;
using PayLink.Modules.Accounts.Infrastructure.Persistence;
using PayLink.Modules.Audit.Infrastructure;
using PayLink.Modules.Audit.Infrastructure.Persistence;
using PayLink.Modules.BillerCatalog.Infrastructure;
using PayLink.Modules.BillerCatalog.Infrastructure.Persistence;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Infrastructure;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;
using PayLink.Modules.FeesAndCommissions.Infrastructure;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
using PayLink.Modules.FraudChecks.Infrastructure;
using PayLink.Modules.FraudChecks.Infrastructure.Persistence;
using PayLink.Modules.Notifications.Infrastructure;
using PayLink.Modules.Notifications.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;
using PayLink.Modules.Reconciliation.Infrastructure;
using PayLink.Modules.Reconciliation.Infrastructure.Persistence;

namespace PayLink.Api.DependencyInjection;

public static class PayLinkModules
{
    public static IServiceCollection AddPayLinkModules(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddHttpContextAccessor();
        services.AddInProcessEventBus();
        services.TryAddSingleton(TimeProvider.System);
        services.Configure<FeePromotionOptions>(configuration.GetSection(FeePromotionOptions.SectionName));
        services.AddAccountsModule(configuration);
        services.AddBillerCatalogModule(configuration);
        services.AddPaymentProcessingModule(configuration);
        services.AddBillerIntegrationModule(configuration);
        services.AddFeesAndCommissionsModule(configuration);
        services.AddFraudChecksModule(configuration);
        services.AddNotificationsModule(configuration);
        services.AddReconciliationModule(configuration);
        services.AddAuditModule(configuration);
        services.AddScoped<IPaymentResolutionGateway, PaymentResolutionGateway>();

        if (configuration.GetValue<bool>("BillerIntegration:UseLiveAdapters"))
        {
            services.TryAddScoped<IFeeCalculator, CategoryAndPromotionFeeCalculator>();
            services.Replace(ServiceDescriptor.Scoped<IBillerGateway, BillerGatewayAdapter>());
        }
        else
        {
            services.TryAddSingleton<IFeeCalculator, DefaultFeeCalculator>();
        }

        return services;
    }

    public static async Task MigratePayLinkDatabasesAsync(this IServiceProvider services, CancellationToken cancellationToken = default)
    {
        using var scope = services.CreateScope();
        DbContext[] contexts =
        [
            scope.ServiceProvider.GetRequiredService<AccountsDbContext>(),
            scope.ServiceProvider.GetRequiredService<BillerCatalogDbContext>(),
            scope.ServiceProvider.GetRequiredService<PaymentProcessingDbContext>(),
            scope.ServiceProvider.GetRequiredService<BillerIntegrationDbContext>(),
            scope.ServiceProvider.GetRequiredService<FeesAndCommissionsDbContext>(),
            scope.ServiceProvider.GetRequiredService<FraudChecksDbContext>(),
            scope.ServiceProvider.GetRequiredService<NotificationsDbContext>(),
            scope.ServiceProvider.GetRequiredService<ReconciliationDbContext>(),
            scope.ServiceProvider.GetRequiredService<AuditDbContext>()
        ];

        foreach (var context in contexts)
        {
            await context.Database.MigrateAsync(cancellationToken);
        }

        await BillerCatalogSeeder.SeedAsync(
            scope.ServiceProvider.GetRequiredService<BillerCatalogDbContext>(),
            cancellationToken);
        await AccountSeeder.SeedAdminAsync(scope.ServiceProvider, cancellationToken);
        await AccountSeeder.SeedSampleAccountsAsync(scope.ServiceProvider, cancellationToken);

        var accountsDb = scope.ServiceProvider.GetRequiredService<AccountsDbContext>();
        var userIdsByEmail = await accountsDb.Users
            .Where(u => u.Email != null)
            .ToDictionaryAsync(u => u.Email!, u => u.Id, StringComparer.OrdinalIgnoreCase, cancellationToken);

        var billerDb = scope.ServiceProvider.GetRequiredService<BillerCatalogDbContext>();
        var billerServiceIds = await billerDb.Billers
            .SelectMany(b => b.Services.Select(s => s.Id))
            .OrderBy(id => id)
            .ToListAsync(cancellationToken);

        await PaymentProcessingSeeder.SeedAsync(
            scope.ServiceProvider.GetRequiredService<PaymentProcessingDbContext>(),
            userIdsByEmail,
            billerServiceIds,
            cancellationToken);
        await ReconciliationSeeder.SeedAsync(
            scope.ServiceProvider.GetRequiredService<ReconciliationDbContext>(),
            billerServiceIds,
            cancellationToken);
        await NotificationsSeeder.SeedAsync(
            scope.ServiceProvider.GetRequiredService<NotificationsDbContext>(),
            userIdsByEmail,
            billerServiceIds,
            cancellationToken);
    }
}
