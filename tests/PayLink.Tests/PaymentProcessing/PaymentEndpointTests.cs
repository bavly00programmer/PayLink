using System.Net;
using System.Net.Http.Json;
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
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
using PayLink.Modules.FeesAndCommissions.Application.Contracts;

namespace PayLink.Tests.PaymentProcessing;

public sealed class PaymentApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly SqliteConnection _feesConnection = new("DataSource=:memory:");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _connection.Open();
        _feesConnection.Open();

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

            // These endpoint tests target Payment Processing behavior. Wallet and customer risk
            // are supplied by deterministic test adapters; Accounts has separate integration tests.
            services.RemoveAll<IWalletGateway>();
            services.RemoveAll<ICustomerRiskProfileProvider>();
            services.AddScoped<IWalletGateway, SimulatedWalletGateway>();
            services.AddScoped<ICustomerRiskProfileProvider, SimulatedRiskProfileProvider>();
        });
    }

    public void EnsureDatabase()
    {
        using var scope = Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<PaymentProcessingDbContext>().Database.EnsureCreated();
        scope.ServiceProvider.GetRequiredService<FeesAndCommissionsDbContext>().Database.EnsureCreated();
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _connection.Dispose();
            _feesConnection.Dispose();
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
        _client = factory.CreateClient();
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

    [Fact]
    public async Task UseLiveAdapters_False_Uses_StandardFee_Without_Calling_FeeCalculator()
    {
        var spyCalculator = new SpyFeeCalculator(9.99m);
        using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["BillerIntegration:UseLiveAdapters"] = "false"
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IFeeCalculator>();
                services.AddSingleton<IFeeCalculator>(spyCalculator);
            });
        });
        using var client = factory.CreateClient();

        var request = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(NewId(), 1, 100m))
        };
        request.Headers.Add("Idempotency-Key", NewId());

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(body);
        Assert.Equal(2.50m, body.FeeAmount);
        Assert.Equal(102.50m, body.TotalAmount);
        Assert.Equal(0, spyCalculator.Calls);
    }

    [Fact]
    public async Task UseLiveAdapters_True_Uses_IFeeCalculator_For_ServiceFee()
    {
        var spyCalculator = new SpyFeeCalculator(4.00m);
        using var factory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["BillerIntegration:UseLiveAdapters"] = "true"
                }));
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IFeeCalculator>();
                services.AddSingleton<IFeeCalculator>(spyCalculator);
            });
        });
        using var client = factory.CreateClient();

        var request = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(NewId(), 2, 100m))
        };
        request.Headers.Add("Idempotency-Key", NewId());

        using var response = await client.SendAsync(request);
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(body);
        Assert.Equal(4.00m, body.FeeAmount);
        Assert.Equal(104.00m, body.TotalAmount);
        Assert.Equal(1, spyCalculator.Calls);
    }

    private sealed class SpyFeeCalculator(decimal fee) : IFeeCalculator
    {
        public int Calls { get; private set; }

        public ValueTask<decimal> CalculateFeeAsync(int billerServiceId, decimal billAmount, CancellationToken cancellationToken = default)
        {
            Calls++;
            return ValueTask.FromResult(fee);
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
