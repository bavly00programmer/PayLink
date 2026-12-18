using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Api.Endpoints;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Infrastructure.Persistence;
using PayLink.Modules.BillerIntegration.Domain.Retries;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.TopUpNet;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.Tests.Api;

public sealed class LiveRetryWorkerApiFactory : WebApplicationFactory<Program>
{
    private readonly string _paymentsCs = $"Data Source=paylink-retry-payments-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    private readonly string _catalogCs = $"Data Source=paylink-retry-catalog-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    private readonly string _billerIntegrationCs = $"Data Source=paylink-retry-biller-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    private readonly string _feesCs = $"Data Source=paylink-retry-fees-{Guid.NewGuid():N};Mode=Memory;Cache=Shared";
    private SqliteConnection? _paymentsConnection;
    private SqliteConnection? _catalogConnection;
    private SqliteConnection? _billerIntegrationConnection;
    private SqliteConnection? _feesConnection;

    private sealed class AllowAllWalletGateway : IWalletGateway
    {
        public Task<bool> TryHoldAsync(string customerId, string paymentReference, decimal amount, CancellationToken cancellationToken = default)
            => Task.FromResult(true);

        public Task ReleaseAsync(string paymentReference, CancellationToken cancellationToken = default)
            => Task.CompletedTask;

        public Task CaptureAsync(string paymentReference, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
        public Task CreditAgentCommissionAsync(string agentId, string paymentReference, decimal amount, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }



    public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Handler { get; set; } =
        (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _paymentsConnection = new SqliteConnection(_paymentsCs);
        _catalogConnection = new SqliteConnection(_catalogCs);
        _billerIntegrationConnection = new SqliteConnection(_billerIntegrationCs);
        _feesConnection = new SqliteConnection(_feesCs);
        _paymentsConnection.Open();
        _catalogConnection.Open();
        _billerIntegrationConnection.Open();
        _feesConnection.Open();

        builder.UseSetting("BillerIntegration:UseLiveAdapters", "true");
        builder.UseSetting("Workers:Enabled", "true");
        builder.UseSetting("BillerIntegration:TopUpNet:BaseUrl", "http://mock-topupnet:8080");
        builder.UseSetting("BillerIntegration:TopUpNet:Timeout", "00:00:00.120");
        builder.UseSetting("BillerIntegration:Retry:PollInterval", "00:00:00.025");
        builder.UseSetting("BillerIntegration:Retry:RetryIntervals:0", "00:00:00.025");
        builder.UseSetting("BillerIntegration:Retry:RetryIntervals:1", "00:00:00.025");
        builder.UseSetting("BillerIntegration:Retry:RetryIntervals:2", "00:00:00.025");

        builder.ConfigureServices(services =>
        {
            ReplaceDbContext<PaymentProcessingDbContext>(services, _paymentsCs);
            ReplaceDbContext<BillerCatalogDbContext>(services, _catalogCs);
            ReplaceDbContext<BillerIntegrationDbContext>(services, _billerIntegrationCs);
            ReplaceDbContext<FeesAndCommissionsDbContext>(services, _feesCs);

            services.RemoveAll<IWalletGateway>();
            services.RemoveAll<ICustomerRiskProfileProvider>();
            services.AddSingleton<IWalletGateway, AllowAllWalletGateway>();
            services.AddScoped<ICustomerRiskProfileProvider, SimulatedRiskProfileProvider>();

            services.AddHttpClient<TopUpNetAdapter>()
                .ConfigurePrimaryHttpMessageHandler(() => new DelegatingStubHandler(this));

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
        await scope.ServiceProvider.GetRequiredService<BillerIntegrationDbContext>().Database.EnsureCreatedAsync();
        await scope.ServiceProvider.GetRequiredService<FeesAndCommissionsDbContext>().Database.EnsureCreatedAsync();

        var catalogDb = scope.ServiceProvider.GetRequiredService<BillerCatalogDbContext>();
        await catalogDb.Database.EnsureCreatedAsync();
        await BillerCatalogSeeder.SeedAsync(catalogDb);

        var reader = scope.ServiceProvider.GetRequiredService<IBillerCatalogReader>();
        var topUp = await reader.GetServiceByCodeAsync("TOPUP_MOBILE");
        return topUp!.ServiceId;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _paymentsConnection?.Dispose();
            _catalogConnection?.Dispose();
            _billerIntegrationConnection?.Dispose();
            _feesConnection?.Dispose();
        }
    }

    private static void ReplaceDbContext<TContext>(IServiceCollection services, string connectionString)
        where TContext : DbContext
    {
        var toRemove = services
            .Where(d => d.ServiceType == typeof(DbContextOptions<TContext>)
                        || d.ServiceType == typeof(IDbContextOptionsConfiguration<TContext>))
            .ToList();
        foreach (var descriptor in toRemove) services.Remove(descriptor);

        services.AddDbContext<TContext>(options => options.UseSqlite(connectionString));
    }

    private sealed class DelegatingStubHandler(LiveRetryWorkerApiFactory owner) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => owner.Handler(request, cancellationToken);
    }
}

public sealed class BillerRetryWorkerEndpointTests : IClassFixture<LiveRetryWorkerApiFactory>
{
    private readonly LiveRetryWorkerApiFactory _factory;

    public BillerRetryWorkerEndpointTests(LiveRetryWorkerApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Timed_Out_Payment_Is_Recovered_To_Completed_By_Background_Retry_Worker()
    {
        var topUpServiceId = await _factory.EnsureSeededAsync();

        _factory.Handler = async (request, ct) =>
        {
            if (request.Method == HttpMethod.Post)
            {
                await Task.Delay(TimeSpan.FromSeconds(2), ct);
                return new HttpResponseMessage(HttpStatusCode.OK);
            }

            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { status = "Success", transactionId = "TOP-RETRY-OK" })
            };
        };

        using var client = _factory.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(
                Guid.NewGuid().ToString("N"),
                topUpServiceId,
                50m,
                new Dictionary<string, string> { ["MobileNumber"] = "01012345678" }))
        };
        req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));

        using var postResponse = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, postResponse.StatusCode);

        var created = await postResponse.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(created);
        Assert.Equal("Unknown", created.Status);

        PaymentResponse? resolved = null;
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            resolved = await client.GetFromJsonAsync<PaymentResponse>($"/payments/{created.Reference}");
            if (resolved?.Status == "Completed")
            {
                break;
            }

            await Task.Delay(30);
        }

        Assert.NotNull(resolved);
        Assert.Equal("Completed", resolved.Status);

        using var scope = _factory.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<BillerIntegrationDbContext>();
        var job = await db.BillerRetryJobs.SingleAsync(x => x.PaymentReference == created.Reference);
        Assert.Equal(BillerRetryJobStatus.Resolved, job.Status);
    }

    [Fact]
    public async Task Timed_Out_Payment_Marks_Retry_Job_Exhausted_After_Three_Failed_Queries()
    {
        var topUpServiceId = await _factory.EnsureSeededAsync();

        _factory.Handler = async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(2), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        };

        using var client = _factory.CreateClient();
        var req = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(
                Guid.NewGuid().ToString("N"),
                topUpServiceId,
                50m,
                new Dictionary<string, string> { ["MobileNumber"] = "01012345678" }))
        };
        req.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));

        using var postResponse = await client.SendAsync(req);
        Assert.Equal(HttpStatusCode.OK, postResponse.StatusCode);

        var created = await postResponse.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(created);
        Assert.Equal("Unknown", created.Status);

        BillerRetryJob? job = null;
        var deadline = DateTime.UtcNow.AddSeconds(15);
        while (DateTime.UtcNow < deadline)
        {
            using var scope = _factory.Services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<BillerIntegrationDbContext>();
            job = await db.BillerRetryJobs.AsNoTracking().SingleOrDefaultAsync(x => x.PaymentReference == created.Reference);
            if (job?.Status == BillerRetryJobStatus.Exhausted)
            {
                break;
            }

            await Task.Delay(30);
        }

        Assert.NotNull(job);
        Assert.True(
            job.Status == BillerRetryJobStatus.Exhausted,
            $"Expected Exhausted, got {job.Status}. Attempts={job.AttemptCount}, CreatedAt={job.CreatedAt:O}, NextAttemptAt={job.NextAttemptAt:O}, LastError={job.LastError}");
        Assert.Equal(3, job.AttemptCount);

        var current = await client.GetFromJsonAsync<PaymentResponse>($"/payments/{created.Reference}");
        Assert.NotNull(current);
        Assert.Equal("Unknown", current.Status);
    }
}
