using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Api.Endpoints;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Infrastructure.Persistence;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;
using PayLink.Modules.Notifications.Domain.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.Tests.Api;

public sealed class SmsOutageNotificationApiFactory : WebApplicationFactory<Program>
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        $"paylink-notifications-hc5-{Guid.NewGuid():N}");

    private string PaymentsDbPath => Path.Combine(_directory, "payments.db");
    private string CatalogDbPath => Path.Combine(_directory, "catalog.db");
    private string NotificationsDbPath => Path.Combine(_directory, "notifications.db");
    private string BillerIntegrationDbPath => Path.Combine(_directory, "billerintegration.db");
    private string FeesDbPath => Path.Combine(_directory, "fees.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Directory.CreateDirectory(_directory);

        builder.UseSetting("Workers:Enabled", "true");
        builder.UseSetting("Notifications:SimulateSmsFailure", "true");
        builder.UseSetting("Notifications:Retry:PollInterval", "00:00:00.020");
        builder.UseSetting("Notifications:Retry:RetryIntervals:0", "00:00:00.020");
        builder.UseSetting("Notifications:Retry:RetryIntervals:1", "00:00:00.020");
        builder.UseSetting("Notifications:Retry:RetryIntervals:2", "00:00:00.020");

        builder.ConfigureServices(services =>
        {
            ReplaceDbContext<PaymentProcessingDbContext>(services, PaymentsDbPath);
            ReplaceDbContext<BillerCatalogDbContext>(services, CatalogDbPath);
            ReplaceDbContext<NotificationsDbContext>(services, NotificationsDbPath);
            ReplaceDbContext<BillerIntegrationDbContext>(services, BillerIntegrationDbPath);
            ReplaceDbContext<PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence.FeesAndCommissionsDbContext>(services, FeesDbPath);

            services.RemoveAll<IWalletGateway>();
            services.RemoveAll<ICustomerRiskProfileProvider>();
            services.AddScoped<IWalletGateway, SimulatedWalletGateway>();
            services.AddScoped<ICustomerRiskProfileProvider, SimulatedRiskProfileProvider>();

            services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "Test";
                    options.DefaultChallengeScheme = "Test";
                })
                .AddScheme<AuthenticationSchemeOptions, PayLink.Tests.PaymentProcessing.PaymentAuthTestHandler>("Test", _ => { });
        });
    }

    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.DefaultRequestHeaders.Add("X-Test-Role", "Agent");
        client.DefaultRequestHeaders.Add("X-Test-UserId", "test-agent");
    }

    public async Task<int> EnsureSeededAsync()
    {
        using var scope = Services.CreateScope();

        await scope.ServiceProvider.GetRequiredService<PaymentProcessingDbContext>().Database.EnsureCreatedAsync();
        var notificationsDb = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
        await notificationsDb.Database.EnsureCreatedAsync();
        await notificationsDb.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;");
        await scope.ServiceProvider.GetRequiredService<BillerIntegrationDbContext>().Database.EnsureCreatedAsync();
        await scope.ServiceProvider.GetRequiredService<PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence.FeesAndCommissionsDbContext>().Database.EnsureCreatedAsync();

        var catalogDb = scope.ServiceProvider.GetRequiredService<BillerCatalogDbContext>();
        await catalogDb.Database.EnsureCreatedAsync();
        await BillerCatalogSeeder.SeedAsync(catalogDb);

        var reader = scope.ServiceProvider.GetRequiredService<IBillerCatalogReader>();
        var electro = await reader.GetServiceByCodeAsync("ELECTRO_BILL");
        return electro!.ServiceId;
    }

    public async Task<IReadOnlyList<Notification>> GetNotificationsAsync(string paymentReference)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
        return await db.Notifications.AsNoTracking()
            .Where(n => n.PaymentReference == paymentReference)
            .OrderBy(n => n.Channel)
            .ToListAsync();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            try { Directory.Delete(_directory, recursive: true); }
            catch (IOException) { /* best-effort temp cleanup */ }
        }
    }

    private static void ReplaceDbContext<TContext>(IServiceCollection services, string dbPath)
        where TContext : DbContext
    {
        var toRemove = services
            .Where(d => d.ServiceType == typeof(DbContextOptions<TContext>)
                        || d.ServiceType == typeof(IDbContextOptionsConfiguration<TContext>))
            .ToList();
        foreach (var descriptor in toRemove) services.Remove(descriptor);

        services.AddDbContext<TContext>(options => options.UseSqlite($"Data Source={dbPath};Default Timeout=30"));
    }
}

public sealed class NotificationHardCase5EndpointTests(SmsOutageNotificationApiFactory factory)
    : IClassFixture<SmsOutageNotificationApiFactory>
{
    private static async Task WaitUntilAsync(Func<Task<bool>> condition, string because)
    {
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline)
        {
            if (await condition())
            {
                return;
            }

            await Task.Delay(50);
        }

        Assert.Fail($"Timed out waiting for: {because}");
    }

    private async Task<PaymentResponse> PostPaymentAsync(int billerServiceId, decimal amount)
    {
        using var client = factory.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(
                Guid.NewGuid().ToString("N"),
                billerServiceId,
                amount))
        };
        req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));

        using var response = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(body);
        return body;
    }

    [Fact]
    public async Task HardCase5_Sms_Outage_Retries_Three_Times_To_Undelivered_While_Push_Email_And_Payment_Succeed()
    {
        var serviceId = await factory.EnsureSeededAsync();

        var sw = Stopwatch.StartNew();
        var payment = await PostPaymentAsync(serviceId, 250m);
        sw.Stop();

        Assert.Equal("Completed", payment.Status);
        // Payment completion must not block waiting on notification retries
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(5), $"Payment took {sw.Elapsed}");

        await WaitUntilAsync(async () =>
        {
            var rows = await factory.GetNotificationsAsync(payment.Reference);
            if (rows.Count != 3) return false;

            var sms = rows.SingleOrDefault(n => n.Channel == NotificationChannel.SMS);
            var email = rows.SingleOrDefault(n => n.Channel == NotificationChannel.Email);
            var push = rows.SingleOrDefault(n => n.Channel == NotificationChannel.Push);

            return sms is { Status: NotificationStatus.Undelivered }
                   && email is { Status: NotificationStatus.Sent }
                   && push is { Status: NotificationStatus.Sent };
        }, "SMS Undelivered after 3 retries and Email/Push Sent");

        var rows = await factory.GetNotificationsAsync(payment.Reference);

        var smsRow = rows.Single(n => n.Channel == NotificationChannel.SMS);
        Assert.Equal(NotificationStatus.Undelivered, smsRow.Status);
        Assert.Equal(3, smsRow.RetryCount);
        Assert.Null(smsRow.NextRetryAt);
        Assert.Null(smsRow.SentAt);
        Assert.Contains("Simulated SMS gateway outage", smsRow.LastError);

        var emailRow = rows.Single(n => n.Channel == NotificationChannel.Email);
        Assert.Equal(NotificationStatus.Sent, emailRow.Status);
        Assert.Equal(0, emailRow.RetryCount);
        Assert.NotNull(emailRow.SentAt);

        var pushRow = rows.Single(n => n.Channel == NotificationChannel.Push);
        Assert.Equal(NotificationStatus.Sent, pushRow.Status);
        Assert.Equal(0, pushRow.RetryCount);
        Assert.NotNull(pushRow.SentAt);
    }

    [Fact]
    public async Task HardCase5_Payment_Burst_Throughput_Remains_Unaffected_During_Sms_Outage()
    {
        var serviceId = await factory.EnsureSeededAsync();

        var sw = Stopwatch.StartNew();
        var tasks = Enumerable.Range(0, 10)
            .Select(_ => PostPaymentAsync(serviceId, 100m))
            .ToArray();
        var payments = await Task.WhenAll(tasks);
        sw.Stop();

        Assert.All(payments, p => Assert.Equal("Completed", p.Status));
        Assert.True(sw.Elapsed < TimeSpan.FromSeconds(10), $"10-payment burst took {sw.Elapsed}");

        await WaitUntilAsync(async () =>
        {
            foreach (var p in payments)
            {
                var rows = await factory.GetNotificationsAsync(p.Reference);
                if (rows.Count != 3) return false;
                if (rows.Single(n => n.Channel == NotificationChannel.SMS).Status != NotificationStatus.Undelivered)
                    return false;
                if (rows.Single(n => n.Channel == NotificationChannel.Email).Status != NotificationStatus.Sent)
                    return false;
                if (rows.Single(n => n.Channel == NotificationChannel.Push).Status != NotificationStatus.Sent)
                    return false;
            }
            return true;
        }, "all burst notifications to resolve during SMS outage");
    }
}
