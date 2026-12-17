using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PayLink.Api.Integrations;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Domain.Billers;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Domain.Retries;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;
using PayLink.Modules.BillerIntegration.Infrastructure.Retries;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using IntegrationOutcome = PayLink.Modules.BillerIntegration.Application.Billers.BillerOutcome;
using PaymentOutcome = PayLink.Modules.PaymentProcessing.Application.Payments.BillerOutcome;

namespace PayLink.Tests.Api;

public sealed class BillerRetrySchedulingTests
{
    private sealed class StubCatalogReader(BillerServiceDetails service) : IBillerCatalogReader
    {
        public Task<IReadOnlyList<BillerSummary>> GetActiveBillersAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<BillerSummary>>([]);

        public Task<BillerWithServices?> GetActiveServicesByBillerCodeAsync(string billerCode, CancellationToken cancellationToken = default)
            => Task.FromResult<BillerWithServices?>(null);

        public Task<BillerServiceDetails?> GetServiceByIdAsync(int serviceId, CancellationToken cancellationToken = default)
            => Task.FromResult<BillerServiceDetails?>(service);

        public Task<BillerServiceDetails?> GetServiceByCodeAsync(string serviceCode, CancellationToken cancellationToken = default)
            => Task.FromResult<BillerServiceDetails?>(null);
    }

    private sealed class StubAdapterFactory(IBillerAdapter adapter) : IBillerAdapterFactory
    {
        public IBillerAdapter Resolve(string billerCode) => adapter;
    }

    private sealed class DelegateAdapter(string billerCode, Func<CancellationToken, Task<BillerResult>> onPay) : IBillerAdapter
    {
        public string BillerCode { get; } = billerCode;

        public Task<BillInquiryResult> InquireAsync(BillInquiryRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new BillInquiryResult(IntegrationOutcome.Success, 100m));

        public Task<BillerResult> PayAsync(BillerPayRequest request, CancellationToken cancellationToken = default)
            => onPay(cancellationToken);
    }

    private static BillerServiceDetails CreateElectroService() => new(
        ServiceId: 1,
        BillerId: 1,
        BillerCode: "ELECTROCO",
        BillerName: "ElectroCo",
        BillerIsActive: true,
        Code: "ELECTRO_BILL",
        Name: "ElectroCo Bill",
        FeeCategory: ServiceFeeCategory.Electricity,
        IntegrationMode: BillerIntegrationMode.LiveSync,
        MinAmount: 10m,
        MaxAmount: 10000m,
        IsActive: true,
        RequiredInputFields: [new RequiredInputFieldDto("MeterNumber", "Meter Number", "string", true)]);

    private static async Task<(ServiceProvider Provider, SqliteConnection Connection)> CreateServiceProviderAsync()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var services = new ServiceCollection();
        services.AddSingleton(TimeProvider.System);
        services.AddDbContext<BillerIntegrationDbContext>(opt => opt.UseSqlite(connection));
        services.Configure<BillerRetryOptions>(opt =>
        {
            opt.RetryIntervals =
            [
                TimeSpan.FromMinutes(1),
                TimeSpan.FromMinutes(5),
                TimeSpan.FromMinutes(15)
            ];
        });
        services.AddSingleton<IBillerRetryScheduler, BillerRetryScheduler>();

        var provider = services.BuildServiceProvider();
        using var scope = provider.CreateScope();
        await scope.ServiceProvider.GetRequiredService<BillerIntegrationDbContext>().Database.EnsureCreatedAsync();
        return (provider, connection);
    }

    [Fact]
    public async Task Internal_Biller_Timeout_Persists_Pending_Retry_Job()
    {
        var (provider, connection) = await CreateServiceProviderAsync();
        await using var _ = provider;
        await using var __ = connection;

        var adapter = new DelegateAdapter("ELECTROCO", _ => Task.FromResult(
            new BillerResult(IntegrationOutcome.Timeout, "TIMEOUT", "9s timeout")));
        var scheduler = provider.GetRequiredService<IBillerRetryScheduler>();
        var gateway = new BillerGatewayAdapter(
            new StubCatalogReader(CreateElectroService()),
            new StubAdapterFactory(adapter),
            scheduler);

        var result = await gateway.PayWithResultAsync(new BillerPaymentRequest(
            "PAY-TMO-1",
            1,
            100m,
            new Dictionary<string, string> { ["MeterNumber"] = "MTR-99" }));

        Assert.Equal(PaymentOutcome.Timeout, result.Outcome);

        using var verifyScope = provider.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<BillerIntegrationDbContext>();
        var job = await db.BillerRetryJobs.SingleAsync();
        Assert.Equal("PAY-TMO-1", job.PaymentReference);
        Assert.Equal("ELECTROCO", job.BillerCode);
        Assert.Equal(BillerRetryJobStatus.Pending, job.Status);
        Assert.Equal(0, job.AttemptCount);
        Assert.Equal("MTR-99", job.GetCustomerInput()["MeterNumber"]);
    }

    [Fact]
    public async Task Linked_Cancellation_When_Caller_Still_Connected_Persists_Retry_Job_Without_ObjectDisposedException()
    {
        var (provider, connection) = await CreateServiceProviderAsync();
        await using var _ = provider;
        await using var __ = connection;

        using var callerRequestAbortedCts = new CancellationTokenSource();
        using var paymentTimeoutCts = new CancellationTokenSource();
        var httpContext = new DefaultHttpContext
        {
            RequestAborted = callerRequestAbortedCts.Token
        };
        var httpContextAccessor = new HttpContextAccessor { HttpContext = httpContext };

        var adapter = new DelegateAdapter("ELECTROCO", ct =>
        {
            paymentTimeoutCts.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new BillerResult(IntegrationOutcome.Success));
        });

        var scheduler = provider.GetRequiredService<IBillerRetryScheduler>();
        var gateway = new BillerGatewayAdapter(
            new StubCatalogReader(CreateElectroService()),
            new StubAdapterFactory(adapter),
            scheduler,
            httpContextAccessor);

        var result = await gateway.PayWithResultAsync(
            new BillerPaymentRequest(
                "PAY-CANCEL-1",
                1,
                100m,
                new Dictionary<string, string> { ["MeterNumber"] = "MTR-100" }),
            paymentTimeoutCts.Token);

        Assert.Equal(PaymentOutcome.Timeout, result.Outcome);

        using var verifyScope = provider.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<BillerIntegrationDbContext>();
        var job = await db.BillerRetryJobs.SingleAsync();
        Assert.Equal("PAY-CANCEL-1", job.PaymentReference);
        Assert.Equal(BillerRetryJobStatus.Pending, job.Status);
    }

    [Fact]
    public async Task Caller_Disconnect_Does_Not_Persist_Retry_Job_And_Propagates_Cancellation()
    {
        var (provider, connection) = await CreateServiceProviderAsync();
        await using var _ = provider;
        await using var __ = connection;

        using var callerRequestAbortedCts = new CancellationTokenSource();
        var httpContext = new DefaultHttpContext
        {
            RequestAborted = callerRequestAbortedCts.Token
        };
        var httpContextAccessor = new HttpContextAccessor { HttpContext = httpContext };

        var adapter = new DelegateAdapter("ELECTROCO", ct =>
        {
            callerRequestAbortedCts.Cancel();
            ct.ThrowIfCancellationRequested();
            return Task.FromResult(new BillerResult(IntegrationOutcome.Success));
        });

        var scheduler = provider.GetRequiredService<IBillerRetryScheduler>();
        var gateway = new BillerGatewayAdapter(
            new StubCatalogReader(CreateElectroService()),
            new StubAdapterFactory(adapter),
            scheduler,
            httpContextAccessor);

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            gateway.PayWithResultAsync(
                new BillerPaymentRequest(
                    "PAY-DISCONNECT-1",
                    1,
                    100m,
                    new Dictionary<string, string> { ["MeterNumber"] = "MTR-101" }),
                callerRequestAbortedCts.Token));

        using var verifyScope = provider.CreateScope();
        var db = verifyScope.ServiceProvider.GetRequiredService<BillerIntegrationDbContext>();
        Assert.Empty(await db.BillerRetryJobs.ToListAsync());
    }
}
