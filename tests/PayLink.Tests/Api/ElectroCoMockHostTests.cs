extern alias MockHost;

using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;
using MockHost::PayLink.MockBillerHost;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.ElectroCo;

namespace PayLink.Tests.Api;

public sealed class ElectroCoMockHostFactory : WebApplicationFactory<MockBillerHostEntryPoint>
{
    public const string TestSecret = "test-electroco-v2-secret";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("BILLER_MODE", "electroco");
        builder.UseSetting("ELECTROCO_SIGNING_SECRET", TestSecret);
    }
}

public sealed class ElectroCoMockHostTests
{
    private static ElectroCoV2Adapter CreateAdapter(HttpClient client, string secret = ElectroCoMockHostFactory.TestSecret) =>
        new(client, Options.Create(new ElectroCoOptions
        {
            BaseUrl = client.BaseAddress?.ToString() ?? "http://localhost",
            Timeout = TimeSpan.FromSeconds(5),
            SigningSecret = secret
        }));

    [Fact]
    public async Task MockHost_ElectroCo_V2_Rejects_Missing_Or_Invalid_Signature()
    {
        await using var factory = new ElectroCoMockHostFactory();
        using var client = factory.CreateClient();

        using var unsignedResponse = await client.PostAsJsonAsync("/api/v2/bills/inquiry", new { accountNumber = "MTR-1001" });
        Assert.Equal(HttpStatusCode.Unauthorized, unsignedResponse.StatusCode);

        var wrongSecretAdapter = CreateAdapter(client, secret: "wrong-secret");
        var result = await wrongSecretAdapter.InquireAsync(new BillInquiryRequest(
            "ELECTROCO",
            "ELECTRO_BILL",
            new Dictionary<string, string> { ["MeterNumber"] = "MTR-1001" }));

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
        Assert.Equal("INVALID_SIGNATURE", result.ErrorCode);
    }

    [Fact]
    public async Task MockHost_ElectroCo_V2_Supports_Inquiry_Payment_And_Status_Query()
    {
        await using var factory = new ElectroCoMockHostFactory();
        using var client = factory.CreateClient();
        var adapter = CreateAdapter(client);

        var inquiry = await adapter.InquireAsync(new BillInquiryRequest(
            "ELECTROCO",
            "ELECTRO_BILL",
            new Dictionary<string, string> { ["MeterNumber"] = "MTR-1001" }));
        Assert.Equal(BillerOutcome.Success, inquiry.Outcome);
        Assert.Equal(350.00m, inquiry.BillAmount);

        var payment = await adapter.PayAsync(new BillerPayRequest(
            "PAY-MOCK-ELC-1",
            "ELECTROCO",
            "ELECTRO_BILL",
            350.00m,
            new Dictionary<string, string> { ["MeterNumber"] = "MTR-1001" }));
        Assert.Equal(BillerOutcome.Success, payment.Outcome);
        Assert.StartsWith("ELC-", payment.BillerTransactionId);

        var status = await adapter.QueryStatusAsync("PAY-MOCK-ELC-1");
        Assert.Equal(BillerOutcome.Success, status.Outcome);
        Assert.Equal(payment.BillerTransactionId, status.BillerTransactionId);
    }
}
