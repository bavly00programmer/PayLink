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
using PayLink.Modules.PaymentProcessing.Infrastructure;
using PayLink.Api.Endpoints;
using PayLink.BuildingBlocks.Contracts;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;
using PayLink.Modules.BillerCatalog.Infrastructure.Persistence;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
using PayLink.Modules.Accounts.Infrastructure.Persistence;
using PayLink.Modules.FeesAndCommissions.Application.Contracts;

namespace PayLink.Tests.PaymentProcessing;

public sealed class PaymentApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly SqliteConnection _feesConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _catalogConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _accountsConnection = new("DataSource=:memory:");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _connection.Open();
        _feesConnection.Open();
        _catalogConnection.Open();
        _accountsConnection.Open();

        builder.ConfigureServices(services =>
        {
            // Replace the SQL Server registration of the payments DbContext with an in-memory SQLite database.
            var toRemove = services
                .Where(d => d.ServiceType == typeof(DbContextOptions<PaymentProcessingDbContext>)
                            || d.ServiceType == typeof(IDbContextOptionsConfiguration<PaymentProcessingDbContext>))
                .ToList();
            foreach (var descriptor in toRemove) services.Remove(descriptor);

            services.AddDbContext<PaymentProcessingDbContext>(options => options.UseSqlite(_connection));

            var feeOptions = services.Where(d => d.ServiceType == typeof(DbContextOptions<FeesAndCommissionsDbContext>)
                || d.ServiceType == typeof(IDbContextOptionsConfiguration<FeesAndCommissionsDbContext>)).ToList();
            foreach (var descriptor in feeOptions) services.Remove(descriptor);
            services.AddDbContext<FeesAndCommissionsDbContext>(options => options.UseSqlite(_feesConnection));

            var catalogOptions = services.Where(d => d.ServiceType == typeof(DbContextOptions<BillerCatalogDbContext>)
                || d.ServiceType == typeof(IDbContextOptionsConfiguration<BillerCatalogDbContext>)).ToList();
            foreach (var descriptor in catalogOptions) services.Remove(descriptor);
            services.AddDbContext<BillerCatalogDbContext>(options => options.UseSqlite(_catalogConnection));

            var accountsOptions = services.Where(d => d.ServiceType == typeof(DbContextOptions<AccountsDbContext>)
                || d.ServiceType == typeof(IDbContextOptionsConfiguration<AccountsDbContext>)).ToList();
            foreach (var descriptor in accountsOptions) services.Remove(descriptor);
            services.AddDbContext<AccountsDbContext>(options => options.UseSqlite(_accountsConnection));

            // These endpoint tests target Payment Processing behavior. Wallet and customer risk
            // are supplied by deterministic test adapters; Accounts has separate integration tests.
            services.RemoveAll<IWalletGateway>();
            services.RemoveAll<ICustomerRiskProfileProvider>();
            services.AddScoped<IWalletGateway, SimulatedWalletGateway>();
            services.AddScoped<ICustomerRiskProfileProvider, SimulatedRiskProfileProvider>();

            services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "Test";
                    options.DefaultChallengeScheme = "Test";
                })
                .AddScheme<AuthenticationSchemeOptions, PaymentAuthTestHandler>("Test", _ => { });
        });
    }

    public HttpClient CreateAgentClient(string agentId = "test-agent")
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", "Agent");
        client.DefaultRequestHeaders.Add("X-Test-UserId", agentId);
        return client;
    }

    public void EnsureDatabase()
    {
        using var scope = Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<PaymentProcessingDbContext>().Database.EnsureCreated();
        scope.ServiceProvider.GetRequiredService<FeesAndCommissionsDbContext>().Database.EnsureCreated();
        scope.ServiceProvider.GetRequiredService<AccountsDbContext>().Database.EnsureCreated();
        var catalogDb = scope.ServiceProvider.GetRequiredService<BillerCatalogDbContext>();
        catalogDb.Database.EnsureCreated();
        BillerCatalogSeeder.SeedAsync(catalogDb).GetAwaiter().GetResult();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _connection.Dispose();
            _feesConnection.Dispose();
            _catalogConnection.Dispose();
            _accountsConnection.Dispose();
        }
    }
}

public sealed class PaymentEndpointTests : IClassFixture<PaymentApiFactory>
{
    private readonly PaymentApiFactory _factory;
    private readonly HttpClient _client;

    public PaymentEndpointTests(PaymentApiFactory factory)
    {
        _factory = factory;
        factory.EnsureDatabase();
        _client = factory.CreateAgentClient();
    }

    private Task<HttpResponseMessage> PostAsync(string customerId, decimal amount, string? idempotencyKey)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(customerId, 1, amount))
        };
        if (idempotencyKey is not null) request.Headers.Add("Idempotency-Key", idempotencyKey);
        return _client.SendAsync(request);
    }

    private static string NewId() => Guid.NewGuid().ToString("N");

    [Fact]
    public async Task Successful_Payment_Completes_With_Fee_And_Total()
    {
        using var response = await PostAsync(NewId(), 100m, NewId());

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(body);
        Assert.Equal("Completed", body.Status);
        Assert.Equal(2.50m, body.FeeAmount);
        Assert.Equal(102.50m, body.TotalAmount);
    }

    [Fact]
    public async Task Duplicate_Request_With_Same_Idempotency_Key_Returns_The_Same_Payment()
    {
        var customer = NewId();
        var key = NewId();

        var first = await (await PostAsync(customer, 50m, key)).Content.ReadFromJsonAsync<PaymentResponse>();
        var second = await (await PostAsync(customer, 50m, key)).Content.ReadFromJsonAsync<PaymentResponse>();

        Assert.NotNull(first);
        Assert.NotNull(second);
        Assert.Equal(first.Reference, second.Reference);
    }

    [Fact]
    public async Task Biller_Refusal_Returns_A_Failed_Payment()
    {
        using var response = await PostAsync(NewId(), 13m, NewId()); // simulated biller refuses amount 13

        var body = await response.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(body);
        Assert.Equal("Failed", body.Status);
    }

    [Fact]
    public async Task Biller_Timeout_Leaves_The_Payment_Unknown()
    {
        using var response = await PostAsync(NewId(), 99m, NewId()); // simulated biller times out on amount 99

        var body = await response.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(body);
        Assert.Equal("Unknown", body.Status);
    }

    [Fact]
    public async Task Missing_Idempotency_Key_Is_A_Bad_Request()
    {
        using var response = await PostAsync(NewId(), 100m, null);

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CustomerInput_Is_Forwarded_To_BillerGateway_From_Endpoint()
    {
        var biller = new FakeBillerGateway(BillerOutcome.Success);
        using var factory = _factory.WithWebHostBuilder(builder =>
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IBillerGateway>();
                services.AddScoped<IBillerGateway>(_ => biller);
            }));
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", "Agent");
        client.DefaultRequestHeaders.Add("X-Test-UserId", "test-agent");

        var request = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(
                NewId(),
                1,
                100m,
                new Dictionary<string, string> { ["meterNumber"] = "MTR-777" }))
        };
        request.Headers.Add("Idempotency-Key", NewId());

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var forwarded = Assert.Single(biller.Requests);
        Assert.NotNull(forwarded.CustomerInput);
        Assert.Equal("MTR-777", forwarded.CustomerInput["meterNumber"]);
    }

    [Theory]
    [InlineData("false")]
    [InlineData("true")]
    public async Task Post_payments_resolves_fees_and_active_promotions_through_FeesAndCommissions_regardless_of_UseLiveAdapters(
        string useLiveAdapters)
    {
        using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["BillerIntegration:UseLiveAdapters"] = useLiveAdapters
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IBillerGateway>();
                services.AddScoped<IBillerGateway>(_ => new SimulatedBillerGateway());
            });
        });
        using var scope = factory.Services.CreateScope();
        var fees = scope.ServiceProvider.GetRequiredService<IFeesAndCommissionsService>();
        var now = DateTimeOffset.UtcNow;

        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", "Agent");
        client.DefaultRequestHeaders.Add("X-Test-UserId", "test-agent");

        // Service 4 is NETCO_BILL (Internet): > 200m has 4.00m fee when no promotion is active.
        var regularRequest = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(NewId(), 4, 250.00m))
        };
        regularRequest.Headers.Add("Idempotency-Key", NewId());
        using var regularResponse = await client.SendAsync(regularRequest);
        Assert.Equal(HttpStatusCode.OK, regularResponse.StatusCode);
        var regularBody = await regularResponse.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(regularBody);
        Assert.Equal(4.00m, regularBody.FeeAmount);
        Assert.Equal(254.00m, regularBody.TotalAmount);

        // Create an active promotion on service 4 in FeesAndCommissions; fee must be waived to 0.00m.
        var promo = await fees.CreatePromotionAsync(new PromotionRequest(
            4, $"Promo-{useLiveAdapters}", now.AddHours(-1), now.AddHours(1)));
        try
        {
            var promoRequest = new HttpRequestMessage(HttpMethod.Post, "/payments")
            {
                Content = JsonContent.Create(new InitiatePaymentRequest(NewId(), 4, 250.00m))
            };
            promoRequest.Headers.Add("Idempotency-Key", NewId());
            using var promoResponse = await client.SendAsync(promoRequest);
            Assert.Equal(HttpStatusCode.OK, promoResponse.StatusCode);
            var promoBody = await promoResponse.Content.ReadFromJsonAsync<PaymentResponse>();
            Assert.NotNull(promoBody);
            Assert.Equal(0.00m, promoBody.FeeAmount);
            Assert.Equal(250.00m, promoBody.TotalAmount);
        }
        finally
        {
            await fees.DisablePromotionAsync(promo.Id);
        }
    }

    [Fact]
    public async Task Fee_quote_endpoint_uses_the_requested_strategy()
    {
        var quote = await _client.GetFromJsonAsync<FeeQuote>("/fees/quote?billerServiceId=3&category=Internet&billAmount=200.01");

        Assert.NotNull(quote);
        Assert.Equal(4m, quote.ServiceFee);
        Assert.Equal(204.01m, quote.TotalAmount);
    }
}
