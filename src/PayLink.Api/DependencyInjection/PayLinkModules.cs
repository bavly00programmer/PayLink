using PayLink.BuildingBlocks.InProcess;
using PayLink.Modules.Accounts.Infrastructure;
using PayLink.Modules.Audit.Infrastructure;
using PayLink.Modules.BillerCatalog.Infrastructure;
using PayLink.Modules.BillerIntegration.Infrastructure;
using PayLink.Modules.FeesAndCommissions.Infrastructure;
using PayLink.Modules.FraudChecks.Infrastructure;
using PayLink.Modules.Notifications.Infrastructure;
using PayLink.Modules.PaymentProcessing.Infrastructure;
using PayLink.Modules.Reconciliation.Infrastructure;

namespace PayLink.Api.DependencyInjection;

public static class PayLinkModules
{
    public static IServiceCollection AddPayLinkModules(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddInProcessEventBus();
        services.AddAccountsModule(configuration);
        services.AddBillerCatalogModule(configuration);
        services.AddPaymentProcessingModule(configuration);
        services.AddBillerIntegrationModule(configuration);
        services.AddFeesAndCommissionsModule(configuration);
        services.AddFraudChecksModule(configuration);
        services.AddNotificationsModule(configuration);
        services.AddReconciliationModule(configuration);
        services.AddAuditModule(configuration);
        return services;
    }
}
