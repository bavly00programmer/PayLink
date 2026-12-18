using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Modules.Accounts.Application.Accounts;
using PayLink.Modules.Accounts.Application.Wallet;
using PayLink.Modules.Accounts.Infrastructure.Persistence;
using PayLink.Modules.Accounts.Infrastructure.Services;
using PayLink.Modules.PaymentProcessing.Application.Payments;

namespace PayLink.Modules.Accounts.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddAccountsModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("PayLink")
            ?? throw new InvalidOperationException("Connection string 'PayLink' is required.");

        services.AddDbContext<AccountsDbContext>(options =>
            options.UseSqlServer(connection, sql =>
                sql.MigrationsAssembly(typeof(DependencyInjection).Assembly.FullName)));

        services.TryAddSingleton<TimeProvider>(TimeProvider.System);

        services.AddIdentityCore<ApplicationUser>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.Password.RequiredLength = 8;
            options.Password.RequireDigit = true;
            options.Password.RequireUppercase = true;
            options.Password.RequireLowercase = true;
        })
        .AddRoles<IdentityRole>()
        .AddEntityFrameworkStores<AccountsDbContext>()
        .AddSignInManager();

        services.AddScoped<IAccountManagementService, AccountManagementService>();
        services.AddScoped<IWalletService, WalletService>();

        // These registrations run before AddPaymentProcessingModule. Its TryAdd registrations
        // therefore keep these real Accounts adapters instead of the temporary simulations.
        services.AddScoped<IWalletGateway, WalletGateway>();
        services.AddScoped<ICustomerRiskProfileProvider, CustomerRiskProfileProvider>();
        services.AddScoped<ITemporaryAccountLock, CustomerRiskProfileProvider>();

        return services;
    }
}
