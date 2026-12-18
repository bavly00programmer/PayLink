using System.Net;
using System.Net.Http.Json;
using System.Text;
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
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.AquaCo;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.Tests.Api;

public sealed class LiveAquaCoApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _paymentsConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _catalogConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _feesConnection = new("DataSource=:memory:");

    public SpyWalletGateway WalletGateway { get; } = new();

    public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Handler { get; set; } =
        (_, _) => Task.FromResult(XmlResponse(HttpStatusCode.OK, """
            <soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/" xmlns:aq="http://aquaco.example.com/billing">
              <soapenv:Body>
                <aq:PayBillResponse>
                  <aq:Status>Success</aq:Status>
                  <aq:TransactionId>AQC-LIVE-1</aq:TransactionId>
                </aq:PayBillResponse>
              </soapenv:Body>
            </soapenv:Envelope>
            """));

    public static HttpResponseMessage XmlResponse(HttpStatusCode statusCode, string xml) =>
        new(statusCode)
        {
            Content = new StringContent(xml, Encoding.UTF8, "text/xml")
        };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _paymentsConnection.Open();
        _catalogConnection.Open();
        _feesConnection.Open();

        builder.UseSetting("BillerIntegration:UseLiveAdapters", "true");
        builder.UseSetting("BillerIntegration:AquaCo:BaseUrl", "http://mock-aquaco:8080");
        builder.UseSetting("BillerIntegration:AquaCo:Timeout", "00:00:02");

        builder.ConfigureServices(services =>
        {
            ReplaceDbContext<PaymentProcessingDbContext>(services, _paymentsConnection);
            ReplaceDbContext<BillerCatalogDbContext>(services, _catalogConnection);
            ReplaceDbContext<FeesAndCommissionsDbContext>(services, _feesConnection);

            services.RemoveAll<IWalletGateway>();
            services.RemoveAll<ICustomerRiskProfileProvider>();
            services.AddSingleton<IWalletGateway>(WalletGateway);
            services.AddScoped<ICustomerRiskProfileProvider, SimulatedRiskProfileProvider>();

            services.AddHttpClient<AquaCoAdapter>()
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

    public async Task<int> EnsureAquaCoSeededAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PaymentProcessingDbContext>().Database.EnsureCreatedAsync();
        await scope.ServiceProvider.GetRequiredService<FeesAndCommissionsDbContext>().Database.EnsureCreatedAsync();

        var catalogDb = scope.ServiceProvider.GetRequiredService<BillerCatalogDbContext>();
        await catalogDb.Database.EnsureCreatedAsync();
        await BillerCatalogSeeder.SeedAsync(catalogDb);

        var reader = scope.ServiceProvider.GetRequiredService<IBillerCatalogReader>();
        var aqua = await reader.GetServiceByCodeAsync("AQUA_BILL");
        return aqua!.ServiceId;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _paymentsConnection.Dispose();
            _catalogConnection.Dispose();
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

    private sealed class DelegatingStubHandler(LiveAquaCoApiFactory owner) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => owner.Handler(request, cancellationToken);
    }

    public sealed class SpyWalletGateway : IWalletGateway
    {
        public List<string> HeldReferences { get; } = [];
        public List<string> ReleasedReferences { get; } = [];
        public List<string> CapturedReferences { get; } = [];

        public void Reset()
        {
            HeldReferences.Clear();
            ReleasedReferences.Clear();
            CapturedReferences.Clear();
        }

        public Task<bool> TryHoldAsync(string customerId, string paymentReference, decimal amount, CancellationToken cancellationToken = default)
        {
            HeldReferences.Add(paymentReference);
            return Task.FromResult(true);
        }

        public Task ReleaseAsync(string paymentReference, CancellationToken cancellationToken = default)
        {
            ReleasedReferences.Add(paymentReference);
            return Task.CompletedTask;
        }

        public Task CaptureAsync(string paymentReference, CancellationToken cancellationToken = default)
        {
            CapturedReferences.Add(paymentReference);
            return Task.CompletedTask;
        }
        public Task CreditAgentCommissionAsync(string agentId, string paymentReference, decimal amount, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }


}

public sealed class AquaCoLivePaymentEndpointTests(LiveAquaCoApiFactory factory)
    : IClassFixture<LiveAquaCoApiFactory>
{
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
    public async Task Post_BillInquiries_Returns_AquaCo_BillAmount_And_Water_Fee()
    {
        var aquaServiceId = await factory.EnsureAquaCoSeededAsync();
        factory.Handler = (_, _) => Task.FromResult(LiveAquaCoApiFactory.XmlResponse(HttpStatusCode.OK, """
            <soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/" xmlns:aq="http://aquaco.example.com/billing">
              <soapenv:Body>
                <aq:InquireBillResponse>
                  <aq:Status>Success</aq:Status>
                  <aq:BillAmount>220.50</aq:BillAmount>
                  <aq:ExternalReference>AQC-INQ-1</aq:ExternalReference>
                </aq:InquireBillResponse>
              </soapenv:Body>
            </soapenv:Envelope>
            """));

        using var client = factory.CreateClient();
        using var response = await client.PostAsJsonAsync("/bill-inquiries", new BillInquiryEndpointRequest(
            aquaServiceId,
            new Dictionary<string, string> { ["AccountNumber"] = "ACC-1001" }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<BillInquiryResponse>();
        Assert.NotNull(body);
        Assert.Equal("AQUACO", body.BillerCode);
        Assert.Equal(220.50m, body.BillAmount);
        Assert.Equal(2.50m, body.FeeAmount);
        Assert.Equal(223.00m, body.TotalAmount);
    }

    [Fact]
    public async Task Post_Payments_Completes_Via_Live_AquaCo_Adapter_And_Captures_Hold()
    {
        var aquaServiceId = await factory.EnsureAquaCoSeededAsync();
        factory.WalletGateway.Reset();
        factory.Handler = (_, _) => Task.FromResult(LiveAquaCoApiFactory.XmlResponse(HttpStatusCode.OK, """
            <soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/" xmlns:aq="http://aquaco.example.com/billing">
              <soapenv:Body>
                <aq:PayBillResponse>
                  <aq:Status>Success</aq:Status>
                  <aq:TransactionId>AQC-LIVE-1</aq:TransactionId>
                </aq:PayBillResponse>
              </soapenv:Body>
            </soapenv:Envelope>
            """));

        using var client = factory.CreateClient();
        using var response = await PostPaymentAsync(
            client,
            aquaServiceId,
            220.50m,
            new Dictionary<string, string> { ["AccountNumber"] = "ACC-1001" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(body);
        Assert.Equal("Completed", body.Status);
        Assert.Single(factory.WalletGateway.HeldReferences);
        Assert.Single(factory.WalletGateway.CapturedReferences);
        Assert.Empty(factory.WalletGateway.ReleasedReferences);
    }

    [Fact]
    public async Task Post_Payments_Fails_And_Releases_Hold_On_AquaCo_Soap_Fault_HardCase3()
    {
        var aquaServiceId = await factory.EnsureAquaCoSeededAsync();
        factory.WalletGateway.Reset();
        factory.Handler = (_, _) => Task.FromResult(LiveAquaCoApiFactory.XmlResponse(
            HttpStatusCode.UnprocessableEntity,
            """
            <soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/" xmlns:aq="http://aquaco.example.com/billing">
              <soapenv:Body>
                <soapenv:Fault>
                  <faultcode>soapenv:Client</faultcode>
                  <faultstring>Paid amount exceeds the outstanding bill amount.</faultstring>
                  <detail>
                    <aq:ErrorCode>OVER_BILL_AMOUNT</aq:ErrorCode>
                  </detail>
                </soapenv:Fault>
              </soapenv:Body>
            </soapenv:Envelope>
            """));

        using var client = factory.CreateClient();
        using var response = await PostPaymentAsync(
            client,
            aquaServiceId,
            500.00m,
            new Dictionary<string, string> { ["AccountNumber"] = "ACC-1001" });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(body);
        Assert.Equal("Failed", body.Status);
        Assert.Contains(body.History, h => h.Status == "Failed");
        Assert.Single(factory.WalletGateway.HeldReferences);
        Assert.Single(factory.WalletGateway.ReleasedReferences);
        Assert.Empty(factory.WalletGateway.CapturedReferences);
    }
}
