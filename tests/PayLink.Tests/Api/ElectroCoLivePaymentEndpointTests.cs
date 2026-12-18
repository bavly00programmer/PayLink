using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http;
using PayLink.Api.Endpoints;
using PayLink.Modules.Audit.Application.Auditing;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Infrastructure.Persistence;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.ElectroCo;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.Tests.Api;

public sealed class LiveElectroCoApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _paymentsConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _catalogConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _billerIntegrationConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _feesConnection = new("DataSource=:memory:");

    public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Handler { get; set; } =
        (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = JsonContent.Create(new { status = "Success", transactionId = "ELC-LIVE-1" })
        });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _paymentsConnection.Open();
        _catalogConnection.Open();
        _billerIntegrationConnection.Open();
        _feesConnection.Open();

        builder.UseSetting("BillerIntegration:UseLiveAdapters", "true");
        builder.UseSetting("BillerIntegration:ElectroCo:BaseUrl", "http://mock-electroco:8080");
        builder.UseSetting("BillerIntegration:ElectroCo:Timeout", "00:00:00.150");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IAuditLogger>();
            services.AddSingleton<IAuditLogger, NoOpAuditLogger>();

            ReplaceDbContext<PaymentProcessingDbContext>(services, _paymentsConnection);
            ReplaceDbContext<BillerCatalogDbContext>(services, _catalogConnection);
            ReplaceDbContext<BillerIntegrationDbContext>(services, _billerIntegrationConnection);
            ReplaceDbContext<FeesAndCommissionsDbContext>(services, _feesConnection);

            services.RemoveAll<IWalletGateway>();
            services.RemoveAll<ICustomerRiskProfileProvider>();
            services.AddScoped<IWalletGateway, SimulatedWalletGateway>();
            services.AddScoped<ICustomerRiskProfileProvider, SimulatedRiskProfileProvider>();

            services.AddHttpClient<ElectroCoV2Adapter>()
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

    public async Task<(int ElectroServiceId, int NetCoServiceId)> EnsureSeededAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PaymentProcessingDbContext>().Database.EnsureCreatedAsync();
        await scope.ServiceProvider.GetRequiredService<BillerIntegrationDbContext>().Database.EnsureCreatedAsync();
        await scope.ServiceProvider.GetRequiredService<FeesAndCommissionsDbContext>().Database.EnsureCreatedAsync();

        var catalogDb = scope.ServiceProvider.GetRequiredService<BillerCatalogDbContext>();
        await catalogDb.Database.EnsureCreatedAsync();
        await BillerCatalogSeeder.SeedAsync(catalogDb);

        var reader = scope.ServiceProvider.GetRequiredService<IBillerCatalogReader>();
        var electro = await reader.GetServiceByCodeAsync("ELECTRO_BILL");
        var netCo = await reader.GetServiceByCodeAsync("NETCO_BILL");
        return (electro!.ServiceId, netCo!.ServiceId);
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _paymentsConnection.Dispose();
            _catalogConnection.Dispose();
            _billerIntegrationConnection.Dispose();
            _feesConnection.Dispose();
        }
    }

    private static void ReplaceDbContext<TContext>(IServiceCollection services, SqliteConnection connection)
        where TContext : DbContext
    {
        var toRemove = services
            .Where(d => d.ServiceType == typeof(DbContextOptions<TContext>)
                        || d.ServiceType == typeof(IDbContextOptionsConfiguration<TContext>))
            .ToList();
        foreach (var descriptor in toRemove) services.Remove(descriptor);

        services.AddDbContext<TContext>(options => options.UseSqlite(connection));
    }

    private sealed class DelegatingStubHandler(LiveElectroCoApiFactory owner) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => owner.Handler(request, cancellationToken);
    }
}

public sealed class ElectroCoLivePaymentEndpointTests : IClassFixture<LiveElectroCoApiFactory>
{
    private readonly LiveElectroCoApiFactory _factory;

    public ElectroCoLivePaymentEndpointTests(LiveElectroCoApiFactory factory)
    {
        _factory = factory;
    }

    private async Task<HttpResponseMessage> PostPaymentAsync(
        HttpClient client,
        int billerServiceId,
        decimal amount,
        IReadOnlyDictionary<string, string>? customerInput = null)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(
                Guid.NewGuid().ToString("N"),
                billerServiceId,
                amount,
                customerInput))
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task Post_Payments_Completes_Via_Live_ElectroCo_V2_Adapter()
    {
        var (electroId, _) = await _factory.EnsureSeededAsync();
        string? capturedPath = null;
        string? capturedBody = null;
        bool hasSignature = false;

        _factory.Handler = async (request, ct) =>
        {
            capturedPath = request.RequestUri?.AbsolutePath;
            capturedBody = await request.Content!.ReadAsStringAsync(ct);
            hasSignature = request.Headers.Contains(ElectroCoV2Adapter.SignatureHeaderName);
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { status = "Success", transactionId = "ELC-OK-1" })
            };
        };

        using var client = _factory.CreateClient();
        using var response = await PostPaymentAsync(
            client,
            electroId,
            120m,
            new Dictionary<string, string> { ["MeterNumber"] = "MTR-1001" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("/api/v2/payments", capturedPath);
        Assert.True(hasSignature);
        Assert.Contains("\"amountPiasters\":12000", capturedBody);
        Assert.Contains("\"accountNumber\":\"MTR-1001\"", capturedBody);
        Assert.Contains("\"clientTxRef\":", capturedBody);
        var body = await response.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(body);
        Assert.Equal("Completed", body.Status);
    }

    [Fact]
    public async Task Post_Payments_Fails_When_Required_CustomerInput_Is_Missing()
    {
        var (electroId, _) = await _factory.EnsureSeededAsync();
        var called = false;
        _factory.Handler = (_, _) =>
        {
            called = true;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
        };

        using var client = _factory.CreateClient();
        using var response = await PostPaymentAsync(client, electroId, 120m, customerInput: null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(body);
        Assert.Equal("Failed", body.Status);
        Assert.False(called);
    }

    [Fact]
    public async Task Post_Payments_Fails_For_Batch_Service_NetCo()
    {
        var (_, netCoId) = await _factory.EnsureSeededAsync();

        using var client = _factory.CreateClient();
        using var response = await PostPaymentAsync(
            client,
            netCoId,
            120m,
            new Dictionary<string, string> { ["AccountNumber"] = "ACC-1" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(body);
        Assert.Equal("Failed", body.Status);
    }

    [Fact]
    public async Task Post_Payments_Leaves_Payment_Unknown_When_ElectroCo_Times_Out()
    {
        var (electroId, _) = await _factory.EnsureSeededAsync();
        _factory.Handler = async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        };

        using var client = _factory.CreateClient();
        using var response = await PostPaymentAsync(
            client,
            electroId,
            120m,
            new Dictionary<string, string> { ["MeterNumber"] = "MTR-SLOW" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(body);
        Assert.Equal("Unknown", body.Status);
    }
}
