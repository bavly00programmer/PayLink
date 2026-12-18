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

public sealed class NotificationApiFactory : WebApplicationFactory<Program>
{
    private readonly string _directory = Path.Combine(
        Path.GetTempPath(),
        $"paylink-notifications-api-{Guid.NewGuid():N}");

    private string PaymentsDbPath => Path.Combine(_directory, "payments.db");
    private string CatalogDbPath => Path.Combine(_directory, "catalog.db");
    private string NotificationsDbPath => Path.Combine(_directory, "notifications.db");
    private string BillerIntegrationDbPath => Path.Combine(_directory, "billerintegration.db");
    private string FeesDbPath => Path.Combine(_directory, "fees.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        Directory.CreateDirectory(_directory);

        builder.UseSetting("Workers:Enabled", "true");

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
        // WAL lets the test's polling reads coexist with concurrent dispatch
        // writers (rollback-journal mode starves writers under load).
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

        // Default Timeout (busy timeout) lets concurrent writers (e.g. the
        // notification dispatch loop) wait instead of failing SQLITE_BUSY.
        services.AddDbContext<TContext>(options => options.UseSqlite($"Data Source={dbPath};Default Timeout=30"));
    }
}

public sealed class PaymentNotificationEndpointTests : IClassFixture<NotificationApiFactory>
{
    private readonly NotificationApiFactory _factory;

    public PaymentNotificationEndpointTests(NotificationApiFactory factory)
    {
        _factory = factory;
    }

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
        using var client = _factory.CreateClient();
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
    public async Task Completed_Payment_Produces_Sent_Notifications_On_All_Channels()
    {
        var serviceId = await _factory.EnsureSeededAsync();

        var payment = await PostPaymentAsync(serviceId, 350m);
        Assert.Equal("Completed", payment.Status);

        await WaitUntilAsync(async () =>
        {
            var rows = await _factory.GetNotificationsAsync(payment.Reference);
            return rows.Count == 3 && rows.All(n => n.Status == NotificationStatus.Sent);
        }, "Sent SMS/Email/Push notifications for completed payment");

        var rows = await _factory.GetNotificationsAsync(payment.Reference);
        Assert.Contains(rows, n => n.Channel == NotificationChannel.SMS);
        Assert.Contains(rows, n => n.Channel == NotificationChannel.Email);
        Assert.Contains(rows, n => n.Channel == NotificationChannel.Push);

        Assert.All(rows, row =>
        {
            Assert.Contains("ElectroCo", row.Message);
            Assert.Contains(payment.Reference, row.Message);
            Assert.Contains("350.00", row.Message);
            Assert.Contains("2.50", row.Message);
            Assert.Contains("352.50", row.Message);
            Assert.NotNull(row.SentAt);
            Assert.Equal(0, row.RetryCount);
        });
    }

    [Fact]
    public async Task Failed_Payment_Produces_Sent_Notifications_With_Release_Wording()
    {
        var serviceId = await _factory.EnsureSeededAsync();

        // Simulated biller refuses amount 13 (Hard Case #3 path).
        var payment = await PostPaymentAsync(serviceId, 13m);
        Assert.Equal("Failed", payment.Status);

        await WaitUntilAsync(async () =>
        {
            var rows = await _factory.GetNotificationsAsync(payment.Reference);
            return rows.Count == 3 && rows.All(n => n.Status == NotificationStatus.Sent);
        }, "Sent failure notifications for failed payment");

        var rows = await _factory.GetNotificationsAsync(payment.Reference);
        Assert.All(rows, row =>
        {
            Assert.Contains("ElectroCo", row.Message);
            Assert.Contains(payment.Reference, row.Message);
            Assert.Contains("released", row.Message, StringComparison.OrdinalIgnoreCase);
            Assert.Contains("refused", row.Message, StringComparison.OrdinalIgnoreCase);
        });
    }
}
