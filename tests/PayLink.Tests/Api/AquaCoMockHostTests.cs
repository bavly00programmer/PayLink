extern alias MockHost;

using System.Net;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Options;
using MockHost::PayLink.MockBillerHost;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.AquaCo;

namespace PayLink.Tests.Api;

public sealed class AquaCoMockHostFactory : WebApplicationFactory<MockBillerHostEntryPoint>
{
    public string LatencyMs { get; set; } = "0";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("BILLER_MODE", "aquaco");
        builder.UseSetting("AQUACO_LATENCY_MS", LatencyMs);
    }
}

public sealed class AquaCoMockHostTests
{
    private static AquaCoAdapter CreateAdapter(HttpClient client, TimeSpan? timeout = null) =>
        new(client, Options.Create(new AquaCoOptions
        {
            BaseUrl = client.BaseAddress?.ToString() ?? "http://localhost",
            Timeout = timeout ?? TimeSpan.FromSeconds(5)
        }));

    [Fact]
    public async Task MockHost_AquaCo_Inquiry_And_Valid_Payment_Succeed()
    {
        await using var factory = new AquaCoMockHostFactory();
        using var client = factory.CreateClient();
        var adapter = CreateAdapter(client);

        var inquiry = await adapter.InquireAsync(new BillInquiryRequest(
            "AQUACO",
            "AQUA_BILL",
            new Dictionary<string, string> { ["AccountNumber"] = "ACC-1001" }));

        Assert.Equal(BillerOutcome.Success, inquiry.Outcome);
        Assert.Equal(220.50m, inquiry.BillAmount);

        var payment = await adapter.PayAsync(new BillerPayRequest(
            "PAY-AQC-1",
            "AQUACO",
            "AQUA_BILL",
            220.50m,
            new Dictionary<string, string> { ["AccountNumber"] = "ACC-1001" }));

        Assert.Equal(BillerOutcome.Success, payment.Outcome);
        Assert.StartsWith("AQC-", payment.BillerTransactionId);
    }

    [Fact]
    public async Task MockHost_AquaCo_Rejects_OverBill_Payment_With_Soap_Fault()
    {
        await using var factory = new AquaCoMockHostFactory();
        using var client = factory.CreateClient();
        var adapter = CreateAdapter(client);

        var payment = await adapter.PayAsync(new BillerPayRequest(
            "PAY-AQC-OVER",
            "AQUACO",
            "AQUA_BILL",
            250.00m,
            new Dictionary<string, string> { ["AccountNumber"] = "ACC-1001" }));

        Assert.Equal(BillerOutcome.Refused, payment.Outcome);
        Assert.Equal("OVER_BILL_AMOUNT", payment.ErrorCode);
        Assert.Contains("exceeds", payment.Reason, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task MockHost_AquaCo_Respects_Configured_Latency_Over_Timeout()
    {
        await using var factory = new AquaCoMockHostFactory { LatencyMs = "300" };
        using var client = factory.CreateClient();
        var adapter = CreateAdapter(client, timeout: TimeSpan.FromMilliseconds(50));

        var payment = await adapter.PayAsync(new BillerPayRequest(
            "PAY-AQC-SLOW",
            "AQUACO",
            "AQUA_BILL",
            100.00m,
            new Dictionary<string, string> { ["AccountNumber"] = "ACC-1001" }));

        Assert.Equal(BillerOutcome.Timeout, payment.Outcome);
    }
}
