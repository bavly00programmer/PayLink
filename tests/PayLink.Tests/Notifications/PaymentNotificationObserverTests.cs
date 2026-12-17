using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PayLink.BuildingBlocks.Contracts;
using PayLink.BuildingBlocks.InProcess;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Domain.Billers;
using PayLink.Modules.Notifications.Application.Notifications;
using PayLink.Modules.Notifications.Domain.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Contacts;
using PayLink.Modules.Notifications.Infrastructure.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Persistence;

namespace PayLink.Tests.Notifications;

public sealed class PaymentNotificationObserverTests
{
    private static readonly DateTimeOffset OccurredAt = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    private sealed class FakeCatalogReader : IBillerCatalogReader
    {
        public Task<IReadOnlyList<BillerSummary>> GetActiveBillersAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<BillerSummary>>([]);

        public Task<BillerWithServices?> GetActiveServicesByBillerCodeAsync(string billerCode, CancellationToken cancellationToken = default)
            => Task.FromResult<BillerWithServices?>(null);

        public Task<BillerServiceDetails?> GetServiceByIdAsync(int serviceId, CancellationToken cancellationToken = default)
            => Task.FromResult<BillerServiceDetails?>(new BillerServiceDetails(
                serviceId, 1, "ELECTROCO", "ElectroCo", true, "ELECTRO_BILL", "Electricity Bill",
                ServiceFeeCategory.Electricity, BillerIntegrationMode.LiveSync, 10m, 10000m, true, []));

        public Task<BillerServiceDetails?> GetServiceByCodeAsync(string serviceCode, CancellationToken cancellationToken = default)
            => Task.FromResult<BillerServiceDetails?>(null);
    }

    private sealed class SlowSender : INotificationChannelSender
    {
        public NotificationChannel Channel => NotificationChannel.SMS;

        public async Task SendAsync(NotificationMessage message, CancellationToken cancellationToken = default)
            => await Task.Delay(TimeSpan.FromSeconds(3), cancellationToken);
    }

    private sealed class OkSender(NotificationChannel channel) : INotificationChannelSender
    {
        public NotificationChannel Channel => channel;

        public Task SendAsync(NotificationMessage message, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }

    private static async Task<(ServiceProvider Provider, string DbPath, InProcessEventBus Bus, IHostedService Observer)>
        CreateObserverAsync(Action<IServiceCollection>? configureSenders = null)
    {
        // File-backed database so each scope opens its own connection, like
        // SQL Server pooling in production (a single shared in-memory
        // connection cannot serve the consume/dispatch/poll loops at once).
        var dbPath = Path.Combine(Path.GetTempPath(), $"paylink-notifications-{Guid.NewGuid():N}.db");

        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<TimeProvider>(TimeProvider.System);
        // Default Timeout (busy timeout) lets concurrent dispatch writers
        // wait for each other instead of failing with SQLITE_BUSY.
        services.AddDbContext<NotificationsDbContext>(options => options.UseSqlite($"Data Source={dbPath};Default Timeout=30"));
        services.AddScoped<NotificationEventService>();
        services.AddScoped<NotificationDispatcher>();
        services.AddSingleton<IBillerCatalogReader, FakeCatalogReader>();
        services.AddSingleton<ICustomerContactProvider, SimulatedCustomerContactProvider>();
        services.AddSingleton<InProcessEventBus>();
        services.AddSingleton<IIntegrationEventPublisher>(sp => sp.GetRequiredService<InProcessEventBus>());
        services.AddSingleton<NotificationDispatchQueue>();
        services.AddHostedService<PaymentNotificationObserver>();

        if (configureSenders is null)
        {
            services.AddSingleton<INotificationChannelSender>(new OkSender(NotificationChannel.SMS));
            services.AddSingleton<INotificationChannelSender>(new OkSender(NotificationChannel.Email));
            services.AddSingleton<INotificationChannelSender>(new OkSender(NotificationChannel.Push));
        }
        else
        {
            configureSenders(services);
        }

        var provider = services.BuildServiceProvider();

        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
            await db.Database.EnsureCreatedAsync();
            // WAL lets polling reads coexist with concurrent dispatch writers.
            await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
        }

        var bus = provider.GetRequiredService<InProcessEventBus>();
        var observer = provider.GetServices<IHostedService>().Single();
        return (provider, dbPath, bus, observer);
    }

    private static void DeleteDbFile(string dbPath)
    {
        try { File.Delete(dbPath); } catch (IOException) { }
        try { File.Delete(dbPath + "-wal"); } catch (IOException) { }
        try { File.Delete(dbPath + "-shm"); } catch (IOException) { }
    }

    private static PaymentCompletedIntegrationEvent CompletedEvent(string reference) => new(
        reference,
        "customer-1",
        BillerServiceId: 1,
        BillAmount: 350m,
        ServiceFee: 2.50m,
        TotalAmount: 352.50m,
        OccurredAt);

    private static async Task WaitUntilAsync(Func<Task<bool>> condition, string because)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(25);
        }

        Assert.Fail($"Timed out waiting for: {because}");
    }

    [Fact]
    public async Task Observer_Registered_On_Startup_Consumes_Event_And_Dispatches_Per_Channel_Rows()
    {
        var (provider, dbPath, bus, observer) = await CreateObserverAsync();
        await using var _provider = provider;

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await observer.StartAsync(cts.Token);

        try
        {
            // Published immediately after startup: synchronous subscription
            // registration must mean this event is not lost.
            await bus.PublishAsync(CompletedEvent("PAY-OBS-1"), cts.Token);

            await WaitUntilAsync(async () =>
            {
                using var scope = provider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
                var rows = await db.Notifications.AsNoTracking()
                    .Where(n => n.PaymentReference == "PAY-OBS-1")
                    .ToListAsync();
                return rows.Count == 3 && rows.All(n => n.Status == NotificationStatus.Sent);
            }, "three Sent notification rows for PAY-OBS-1");
        }
        finally
        {
            await observer.StopAsync(CancellationToken.None);
            DeleteDbFile(dbPath);
        }
    }

    [Fact]
    public async Task Slow_Channel_Sender_Does_Not_Block_Insertion_Of_The_Next_Event()
    {
        var (provider, dbPath, bus, observer) = await CreateObserverAsync(services =>
        {
            services.AddSingleton<INotificationChannelSender>(new SlowSender());
            services.AddSingleton<INotificationChannelSender>(new OkSender(NotificationChannel.Email));
            services.AddSingleton<INotificationChannelSender>(new OkSender(NotificationChannel.Push));
        });
        await using var _provider = provider;

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await observer.StartAsync(cts.Token);

        try
        {
            await bus.PublishAsync(CompletedEvent("PAY-OBS-SLOW-1"), cts.Token);
            await bus.PublishAsync(CompletedEvent("PAY-OBS-SLOW-2"), cts.Token);

            // The second event's rows must be inserted while the first SMS
            // dispatch is still blocked in the slow sender.
            await WaitUntilAsync(async () =>
            {
                using var scope = provider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
                return await db.Notifications.AsNoTracking()
                    .CountAsync(n => n.PaymentReference == "PAY-OBS-SLOW-2") == 3;
            }, "inserted rows for PAY-OBS-SLOW-2 despite slow SMS sender");

            using var scope = provider.CreateScope();
            var verifyDb = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
            var firstSms = await verifyDb.Notifications.AsNoTracking()
                .SingleAsync(n => n.PaymentReference == "PAY-OBS-SLOW-1" && n.Channel == NotificationChannel.SMS);
            Assert.Equal(NotificationStatus.Pending, firstSms.Status);
        }
        finally
        {
            await observer.StopAsync(CancellationToken.None);
            DeleteDbFile(dbPath);
        }
    }

    [Fact]
    public async Task Persisted_Pending_Rows_Are_Dispatched_On_Startup_Without_A_New_Event()
    {
        var (provider, dbPath, bus, observer) = await CreateObserverAsync();
        await using var _provider = provider;

        // Simulate a row persisted by a previous process that crashed before
        // its dispatch was enqueued.
        Guid seededId;
        using (var scope = provider.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
            var seeded = Notification.CreatePending(
                "PAY-OBS-STRANDED",
                "customer-1",
                billerServiceId: 1,
                NotificationChannel.Push,
                recipient: "simulated-device-token",
                subject: "Payment completed",
                message: "Payment completed. Reference: PAY-OBS-STRANDED.",
                createdAt: OccurredAt);
            seededId = seeded.Id;
            db.Notifications.Add(seeded);
            await db.SaveChangesAsync();
        }

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await observer.StartAsync(cts.Token);

        try
        {
            await WaitUntilAsync(async () =>
            {
                using var scope = provider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
                var row = await db.Notifications.AsNoTracking().SingleAsync(n => n.Id == seededId);
                return row.Status == NotificationStatus.Sent;
            }, "stranded Pending row dispatched after observer startup");
        }
        finally
        {
            await observer.StopAsync(CancellationToken.None);
            DeleteDbFile(dbPath);
        }
    }

    [Fact]
    public async Task Slow_Sms_Dispatch_Does_Not_Block_Push_Dispatch()
    {
        var (provider, dbPath, bus, observer) = await CreateObserverAsync(services =>
        {
            services.AddSingleton<INotificationChannelSender>(new SlowSender());
            services.AddSingleton<INotificationChannelSender>(new OkSender(NotificationChannel.Email));
            services.AddSingleton<INotificationChannelSender>(new OkSender(NotificationChannel.Push));
        });
        await using var _provider = provider;

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        await observer.StartAsync(cts.Token);

        try
        {
            await bus.PublishAsync(CompletedEvent("PAY-OBS-PAR-1"), cts.Token);

            // Push dispatch must complete while the SMS dispatch is still
            // blocked in the slow sender (3s) — no head-of-line blocking.
            await WaitUntilAsync(async () =>
            {
                using var scope = provider.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
                var push = await db.Notifications.AsNoTracking()
                    .SingleOrDefaultAsync(n => n.PaymentReference == "PAY-OBS-PAR-1" && n.Channel == NotificationChannel.Push);
                return push?.Status == NotificationStatus.Sent;
            }, "Push notification Sent while SMS dispatch is still slow");

            using var scope = provider.CreateScope();
            var verifyDb = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
            var sms = await verifyDb.Notifications.AsNoTracking()
                .SingleAsync(n => n.PaymentReference == "PAY-OBS-PAR-1" && n.Channel == NotificationChannel.SMS);
            Assert.Equal(NotificationStatus.Pending, sms.Status);
        }
        finally
        {
            await observer.StopAsync(CancellationToken.None);
            DeleteDbFile(dbPath);
        }
    }
}
