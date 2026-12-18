using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Api.Endpoints;
using PayLink.Modules.Audit.Application.Auditing;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Domain.Billers;
using PayLink.Modules.BillerCatalog.Infrastructure.Persistence;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.Tests.Api;

public sealed class HardCase8ApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _paymentsConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _catalogConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _billerIntegrationConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _feesConnection = new("DataSource=:memory:");

    public GasCoAdapter Adapter { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _paymentsConnection.Open();
        _catalogConnection.Open();
        _billerIntegrationConnection.Open();
        _feesConnection.Open();

        builder.UseSetting("BillerIntegration:UseLiveAdapters", "true");

        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IAuditLogger>();
            services.AddSingleton<IAuditLogger, NoOpAuditLogger>();

            ReplaceDbContext<PaymentProcessingDbContext>(services, _paymentsConnection);
            ReplaceDbContext<BillerCatalogDbContext>(services, _catalogConnection);
            ReplaceDbContext<BillerIntegrationDbContext>(services, _billerIntegrationConnection);
            ReplaceDbContext<FeesAndCommissionsDbContext>(services, _feesConnection);

            // Register a brand-new biller adapter purely via DI without modifying any existing module.
            services.AddSingleton<IBillerAdapter>(Adapter);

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

    public async Task EnsureDatabasesCreatedAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PaymentProcessingDbContext>().Database.EnsureCreatedAsync();
        await scope.ServiceProvider.GetRequiredService<BillerCatalogDbContext>().Database.EnsureCreatedAsync();
        await scope.ServiceProvider.GetRequiredService<BillerIntegrationDbContext>().Database.EnsureCreatedAsync();
        await scope.ServiceProvider.GetRequiredService<FeesAndCommissionsDbContext>().Database.EnsureCreatedAsync();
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

    public sealed class GasCoAdapter : IBillerAdapter
    {
        public string BillerCode => "GASCO";

        public List<BillInquiryRequest> Inquiries { get; } = [];
        public List<BillerPayRequest> Payments { get; } = [];

        public Task<BillInquiryResult> InquireAsync(BillInquiryRequest request, CancellationToken cancellationToken = default)
        {
            Inquiries.Add(request);
            return Task.FromResult(new BillInquiryResult(
                PayLink.Modules.BillerIntegration.Application.Billers.BillerOutcome.Success,
                BillAmount: 200.00m,
                ExternalReference: "GAS-INQ-001"));
        }

        public Task<BillerResult> PayAsync(BillerPayRequest request, CancellationToken cancellationToken = default)
        {
            Payments.Add(request);
            return Task.FromResult(new BillerResult(
                PayLink.Modules.BillerIntegration.Application.Billers.BillerOutcome.Success,
                BillerTransactionId: "GAS-PAY-001"));
        }
    }
}

public sealed class HardCase8ExtensibilityTests : IClassFixture<HardCase8ApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HardCase8ApiFactory _factory;

    public HardCase8ExtensibilityTests(HardCase8ApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task New_Biller_Onboarded_Via_Catalog_And_Isolated_Adapter_Completes_Inquiry_And_Payment()
    {
        await _factory.EnsureDatabasesCreatedAsync();
        using var client = _factory.CreateClient();
        using var adminClient = _factory.CreateClient();
        adminClient.DefaultRequestHeaders.Remove("X-Test-Role");
        adminClient.DefaultRequestHeaders.Add("X-Test-Role", "Admin");

        // 1. Onboard the new biller and service purely through the catalog admin API.
        using var createBillerResponse = await adminClient.PostAsJsonAsync("/admin/billers", new
        {
            Code = "GASCO",
            Name = "GasCo"
        });
        Assert.Equal(HttpStatusCode.Created, createBillerResponse.StatusCode);
        var biller = await createBillerResponse.Content.ReadFromJsonAsync<BillerSummary>();
        Assert.NotNull(biller);

        using var addServiceResponse = await adminClient.PostAsJsonAsync($"/admin/billers/{biller.Id}/services", new
        {
            Code = "GAS_BILL",
            Name = "Gas Bill",
            FeeCategory = ServiceFeeCategory.Electricity,
            IntegrationMode = BillerIntegrationMode.LiveSync,
            MinAmount = 10m,
            MaxAmount = 5000m,
            RequiredInputFields = new[]
            {
                new RequiredInputFieldDto("ContractNumber", "Contract Number", "string", true)
            }
        });
        Assert.Equal(HttpStatusCode.Created, addServiceResponse.StatusCode);
        var service = await addServiceResponse.Content.ReadFromJsonAsync<BillerServiceDetails>(JsonOptions);
        Assert.NotNull(service);

        // 2. Verify discovery returns the newly onboarded biller and service.
        using var discoveryResponse = await client.GetAsync("/billers/GASCO/services");
        Assert.Equal(HttpStatusCode.OK, discoveryResponse.StatusCode);
        var discovered = await discoveryResponse.Content.ReadFromJsonAsync<BillerWithServices>(JsonOptions);
        Assert.NotNull(discovered);
        Assert.Single(discovered.Services);
        Assert.Equal("GAS_BILL", discovered.Services[0].Code);

        // 3. Complete a bill inquiry against the new adapter without touching any existing module code.
        var customerInput = new Dictionary<string, string> { ["ContractNumber"] = "GAS-9001" };
        using var inquiryResponse = await client.PostAsJsonAsync(
            "/bill-inquiries",
            new BillInquiryEndpointRequest(service.ServiceId, customerInput));

        Assert.Equal(HttpStatusCode.OK, inquiryResponse.StatusCode);
        var inquiry = await inquiryResponse.Content.ReadFromJsonAsync<BillInquiryResponse>();
        Assert.NotNull(inquiry);
        Assert.Equal("GASCO", inquiry.BillerCode);
        Assert.Equal("GAS_BILL", inquiry.ServiceCode);
        Assert.Equal(200.00m, inquiry.BillAmount);
        Assert.Equal(2.50m, inquiry.FeeAmount);
        Assert.Equal(202.50m, inquiry.TotalAmount);
        Assert.Equal("GAS-INQ-001", inquiry.ExternalReference);

        // 4. Complete a payment against the new adapter.
        using var paymentRequest = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(
                "cust-hardcase8",
                service.ServiceId,
                inquiry.BillAmount,
                customerInput))
        };
        paymentRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));

        using var paymentResponse = await client.SendAsync(paymentRequest);
        Assert.Equal(HttpStatusCode.OK, paymentResponse.StatusCode);
        var payment = await paymentResponse.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(payment);
        Assert.Equal("Completed", payment.Status);
        Assert.Equal(200.00m, payment.BillAmount);
        Assert.Equal(2.50m, payment.FeeAmount);
        Assert.Equal(202.50m, payment.TotalAmount);

        Assert.Single(_factory.Adapter.Inquiries);
        Assert.Equal("GAS-9001", _factory.Adapter.Inquiries[0].CustomerInput["ContractNumber"]);
        Assert.Single(_factory.Adapter.Payments);
        Assert.Equal("GAS-9001", _factory.Adapter.Payments[0].CustomerInput["ContractNumber"]);
    }
}
