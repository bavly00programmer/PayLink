using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Modules.Notifications.Application.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Channels;
using PayLink.Modules.Notifications.Infrastructure.Contacts;
using PayLink.Modules.Notifications.Infrastructure.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Persistence;

namespace PayLink.Modules.Notifications.Infrastructure;

public static class DependencyInjection
{
    public static IServiceCollection AddNotificationsModule(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString("PayLink") ?? throw new InvalidOperationException("Connection string 'PayLink' is required.");
        services.AddDbContext<NotificationsDbContext>(options =>
            options.UseSqlServer(connection, sql =>
            {
                sql.MigrationsAssembly(typeof(DependencyInjection).Assembly.FullName);
                sql.MigrationsHistoryTable("__EFMigrationsHistory", "notifications");
            }));

        services.Configure<NotificationFailureOptions>(configuration.GetSection(NotificationFailureOptions.SectionName));
        services.Configure<NotificationRetryOptions>(configuration.GetSection(NotificationRetryOptions.SectionName));

        services.TryAddSingleton(TimeProvider.System);
        services.TryAddScoped<ICustomerContactProvider, SimulatedCustomerContactProvider>();
        services.AddScoped<NotificationEventService>();
        services.AddScoped<NotificationDispatcher>();
        services.AddScoped<NotificationRetryProcessor>();
        services.AddScoped<INotificationReader, NotificationReader>();

        services.AddTransient<INotificationChannelSender, SimulatedSmsSender>();
        services.AddTransient<INotificationChannelSender, SimulatedEmailSender>();
        services.AddTransient<INotificationChannelSender, SimulatedPushSender>();

        services.AddSingleton<NotificationDispatchQueue>();

        if (configuration.GetValue<bool>("Workers:Enabled"))
        {
            services.AddHostedService<PaymentNotificationObserver>();
            services.AddHostedService<NotificationRetryWorker>();
        }

        return services;
    }
}
