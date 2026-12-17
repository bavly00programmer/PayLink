using PayLink.Api.Integrations;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Domain.Billers;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using IntegrationOutcome = PayLink.Modules.BillerIntegration.Application.Billers.BillerOutcome;
using PaymentOutcome = PayLink.Modules.PaymentProcessing.Application.Payments.BillerOutcome;

namespace PayLink.Tests.Api;

public sealed class BillerGatewayAdapterTests
{
    private sealed class StubCatalogReader(BillerServiceDetails? service) : IBillerCatalogReader
    {
        public Task<IReadOnlyList<BillerSummary>> GetActiveBillersAsync(CancellationToken cancellationToken = default)
            => Task.FromResult<IReadOnlyList<BillerSummary>>([]);

        public Task<BillerWithServices?> GetActiveServicesByBillerCodeAsync(string billerCode, CancellationToken cancellationToken = default)
            => Task.FromResult<BillerWithServices?>(null);

        public Task<BillerServiceDetails?> GetServiceByIdAsync(int serviceId, CancellationToken cancellationToken = default)
            => Task.FromResult(service);

        public Task<BillerServiceDetails?> GetServiceByCodeAsync(string serviceCode, CancellationToken cancellationToken = default)
            => Task.FromResult<BillerServiceDetails?>(null);
    }

    private sealed class RecordingAdapter(string billerCode, BillerResult result) : IBillerAdapter
    {
        public string BillerCode { get; } = billerCode;
        public BillerPayRequest? LastPayRequest { get; private set; }

        public Task<BillInquiryResult> InquireAsync(BillInquiryRequest request, CancellationToken cancellationToken = default)
            => Task.FromResult(new BillInquiryResult(IntegrationOutcome.Success, 100m));

        public Task<BillerResult> PayAsync(BillerPayRequest request, CancellationToken cancellationToken = default)
        {
            LastPayRequest = request;
            return Task.FromResult(result);
        }
    }

    private sealed class StubAdapterFactory(IBillerAdapter adapter) : IBillerAdapterFactory
    {
        public IBillerAdapter Resolve(string billerCode) => adapter;
    }

    private static BillerServiceDetails CreateService(
        string billerCode = "ELECTROCO",
        string serviceCode = "ELECTRO_BILL",
        BillerIntegrationMode mode = BillerIntegrationMode.LiveSync,
        params RequiredInputFieldDto[] requiredInputs) =>
        new(
            ServiceId: 1,
            BillerId: 1,
            BillerCode: billerCode,
            BillerName: billerCode,
            BillerIsActive: true,
            Code: serviceCode,
            Name: serviceCode,
            FeeCategory: ServiceFeeCategory.Electricity,
            IntegrationMode: mode,
            MinAmount: 10m,
            MaxAmount: 10000m,
            IsActive: true,
            RequiredInputFields: requiredInputs);

    [Fact]
    public async Task PayWithResultAsync_Refuses_Missing_Required_CustomerInput_Without_Calling_Adapter()
    {
        var service = CreateService(requiredInputs: new RequiredInputFieldDto("MeterNumber", "Meter Number", "string", true));
        var adapter = new RecordingAdapter("ELECTROCO", new BillerResult(IntegrationOutcome.Success));
        var gateway = new BillerGatewayAdapter(new StubCatalogReader(service), new StubAdapterFactory(adapter));

        var result = await gateway.PayWithResultAsync(new BillerPaymentRequest("PAY-1", 1, 100m, CustomerInput: null));

        Assert.Equal(PaymentOutcome.Refused, result.Outcome);
        Assert.Contains("MeterNumber", result.FailureReason);
        Assert.Null(adapter.LastPayRequest);
    }

    [Fact]
    public async Task PayWithResultAsync_Refuses_Batch_Service_Without_Calling_Adapter()
    {
        var service = CreateService("NETCO", "NETCO_BILL", BillerIntegrationMode.Batch,
            new RequiredInputFieldDto("AccountNumber", "Account Number", "string", true));
        var adapter = new RecordingAdapter("NETCO", new BillerResult(IntegrationOutcome.Success));
        var gateway = new BillerGatewayAdapter(new StubCatalogReader(service), new StubAdapterFactory(adapter));

        var result = await gateway.PayWithResultAsync(new BillerPaymentRequest(
            "PAY-2", 4, 100m, new Dictionary<string, string> { ["AccountNumber"] = "ACC-1" }));

        Assert.Equal(PaymentOutcome.Refused, result.Outcome);
        Assert.Contains("Batch", result.FailureReason, StringComparison.OrdinalIgnoreCase);
        Assert.Null(adapter.LastPayRequest);
    }

    [Fact]
    public async Task PayWithResultAsync_Delegates_Valid_Request_And_Translates_Result()
    {
        var service = CreateService(requiredInputs: new RequiredInputFieldDto("MeterNumber", "Meter Number", "string", true));
        var adapter = new RecordingAdapter("ELECTROCO", new BillerResult(IntegrationOutcome.Refused, "INVALID_METER", "Bad meter"));
        var gateway = new BillerGatewayAdapter(new StubCatalogReader(service), new StubAdapterFactory(adapter));

        var result = await gateway.PayWithResultAsync(new BillerPaymentRequest(
            "PAY-3", 1, 150m, new Dictionary<string, string> { ["meterNumber"] = "MTR-42" }));

        Assert.Equal(PaymentOutcome.Refused, result.Outcome);
        Assert.Equal("Bad meter", result.FailureReason);
        Assert.NotNull(adapter.LastPayRequest);
        Assert.Equal("ELECTROCO", adapter.LastPayRequest!.BillerCode);
        Assert.Equal("MTR-42", adapter.LastPayRequest.CustomerInput["meterNumber"]);
    }
}
