extern alias MockHost;

using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using MockHost::PayLink.MockBillerHost;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.TopUpNet;

namespace PayLink.Tests.Api;

public sealed class TopUpNetMockHostFactory : WebApplicationFactory<MockBillerHostEntryPoint>
{
    public const string TestSecret = "test-topupnet-secret";
    public TaskCompletionSource<(string RawBody, string Signature)> CallbackReceived { get; private set; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public void ResetCallback() =>
        CallbackReceived = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("BILLER_MODE", "topupnet");
        builder.UseSetting("TOPUPNET_CALLBACK_URL", "http://paylink.test/callbacks/topupnet");
        builder.UseSetting("TOPUPNET_CALLBACK_SECRET", TestSecret);
        builder.UseSetting("TOPUPNET_CALLBACK_DELAY_MS", "20");

        builder.ConfigureServices(services =>
        {
            services.AddHttpClient("topupnet-callback")
                .ConfigurePrimaryHttpMessageHandler(() => new CallbackCaptureHandler(this));
        });
    }

    private sealed class CallbackCaptureHandler(TopUpNetMockHostFactory owner) : HttpMessageHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = await request.Content!.ReadAsStringAsync(cancellationToken);
            var sig = request.Headers.TryGetValues("X-Biller-Signature", out var values)
                ? values.FirstOrDefault() ?? string.Empty
                : string.Empty;
            owner.CallbackReceived.TrySetResult((body, sig));
            return new HttpResponseMessage(System.Net.HttpStatusCode.OK);
        }
    }
}

public sealed class TopUpNetMockHostTests
{
    private static TopUpNetAdapter CreateAdapter(HttpClient client, TimeSpan? timeout = null) =>
        new(client, Options.Create(new TopUpNetOptions
        {
            BaseUrl = client.BaseAddress?.ToString() ?? "http://localhost",
            Timeout = timeout ?? TimeSpan.FromSeconds(5)
        }));

    [Fact]
    public async Task MockHost_TopUpNet_Accepts_Valid_Payment_And_Sends_Signed_Callback()
    {
        await using var factory = new TopUpNetMockHostFactory();
        using var client = factory.CreateClient();
        var adapter = CreateAdapter(client);

        var result = await adapter.PayAsync(new BillerPayRequest(
            "PAY-MOCK-TOP-1",
            "TOPUPNET",
            "TOPUP_MOBILE",
            50.00m,
            new Dictionary<string, string> { ["MobileNumber"] = "01012345678" }));

        Assert.Equal(BillerOutcome.Accepted, result.Outcome);
        Assert.StartsWith("TOP-", result.BillerTransactionId);

        var (rawBody, signature) = await factory.CallbackReceived.Task.WaitAsync(TimeSpan.FromSeconds(5));
        using var doc = JsonDocument.Parse(rawBody);
        Assert.Equal("PAY-MOCK-TOP-1", doc.RootElement.GetProperty("paymentReference").GetString());
        Assert.Equal("Success", doc.RootElement.GetProperty("status").GetString());
        Assert.False(string.IsNullOrWhiteSpace(doc.RootElement.GetProperty("externalEventId").GetString()));

        var expectedHex = Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(TopUpNetMockHostFactory.TestSecret), Encoding.UTF8.GetBytes(rawBody)));
        Assert.Equal(expectedHex, signature);

        var statusResult = await adapter.QueryStatusAsync("PAY-MOCK-TOP-1");
        Assert.Equal(BillerOutcome.Success, statusResult.Outcome);
    }

    [Fact]
    public async Task MockHost_TopUpNet_Rejects_Invalid_MobileNumber_With_422()
    {
        await using var factory = new TopUpNetMockHostFactory();
        using var client = factory.CreateClient();
        var adapter = CreateAdapter(client);

        var result = await adapter.PayAsync(new BillerPayRequest(
            "PAY-MOCK-TOP-2",
            "TOPUPNET",
            "TOPUP_MOBILE",
            50.00m,
            new Dictionary<string, string> { ["MobileNumber"] = "INVALID-010" }));

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
        Assert.Equal("BILLER_REFUSED", result.ErrorCode);
    }
}
