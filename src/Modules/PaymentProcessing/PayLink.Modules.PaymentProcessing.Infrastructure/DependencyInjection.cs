using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure.Fraud;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;
using PayLink.Modules.FeesAndCommissions.Application.Contracts;
namespace PayLink.Modules.PaymentProcessing.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddPaymentProcessingModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("PayLink") ?? throw new InvalidOperationException("Connection string 'PayLink' is required.");
        services.AddDbContext<PaymentProcessingDbContext>(options => options.UseSqlServer(connection, sql => sql.MigrationsAssembly(typeof(DependencyInjection).Assembly.FullName)));

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddSingleton(new PaymentOptions());

        services.AddScoped<IPaymentRepository, EfPaymentRepository>();
        services.AddScoped<IPaymentReader, EfPaymentRepository>();
        services.AddScoped<IReconciliationPaymentReader, EfPaymentRepository>();
        services.AddScoped<IPaymentActivityReader, EfPaymentActivityReader>();
        services.AddScoped<IFraudScreening, FraudScreeningAdapter>();
        services.AddScoped<PaymentService>();
        services.AddScoped<IRefundRequestRepository, EfRefundRequestRepository>();
        services.AddScoped<RefundService>();

        // Temporary simulated adapters. TryAdd => a teammate's real registration (wallet / biller / risk profile) wins.
        services.TryAddScoped<IWalletGateway, SimulatedWalletGateway>();
        services.TryAddScoped<IAgentCommissionCreditPort, WalletAgentCommissionCreditPort>();
        services.TryAddScoped<IBillerGateway, SimulatedBillerGateway>();
        services.TryAddScoped<ICustomerRiskProfileProvider, SimulatedRiskProfileProvider>();
        services.TryAddScoped<ITemporaryAccountLock, NoOpTemporaryAccountLock>();

        return services;
    }
}
