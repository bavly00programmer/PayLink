using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.ElectroCo;

namespace PayLink.Tests.BillerIntegration;

public sealed class ElectroCoV2AdapterTests
{
    private const string TestSecret = "test-electroco-v2-secret";

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastRequestBody { get; private set; }
        public byte[]? LastRequestBytes { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            if (request.Content is not null)
            {
                LastRequestBytes = await request.Content.ReadAsByteArrayAsync(cancellationToken);
                LastRequestBody = Encoding.UTF8.GetString(LastRequestBytes);
            }

            return await handler(request, cancellationToken);
        }
    }

    private static ElectroCoV2Adapter CreateAdapter(StubHttpMessageHandler handler, TimeSpan? timeout = null)
    {
        var client = new HttpClient(handler) { BaseAddress = new Uri("http://mock-electroco:8080") };
        var options = Options.Create(new ElectroCoOptions
        {
            BaseUrl = "http://mock-electroco:8080",
            Timeout = timeout ?? TimeSpan.FromSeconds(9),
            SigningSecret = TestSecret
        });
        return new ElectroCoV2Adapter(client, options);
    }

    private static string ComputeHmacHex(byte[] bodyBytes, string secret) =>
        Convert.ToHexStringLower(HMACSHA256.HashData(Encoding.UTF8.GetBytes(secret), bodyBytes));

    [Fact]
    public async Task InquireAsync_Posts_V2_AccountNumber_With_Hmac_And_Converts_Piasters_To_Pounds()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { status = "Success", amountPiasters = 35075L, transactionId = "ELC-V2-INQ-1" })
            }));
        var adapter = CreateAdapter(handler);

        var result = await adapter.InquireAsync(new BillInquiryRequest(
            "ELECTROCO",
            "ELECTRO_BILL",
            new Dictionary<string, string> { ["MeterNumber"] = "MTR-1001" }));

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal(350.75m, result.BillAmount);
        Assert.Equal("ELC-V2-INQ-1", result.ExternalReference);
        Assert.Equal(HttpMethod.Post, handler.LastRequest?.Method);
        Assert.Equal("/api/v2/bills/inquiry", handler.LastRequest?.RequestUri?.AbsolutePath);

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        Assert.Equal("MTR-1001", doc.RootElement.GetProperty("accountNumber").GetString());
        Assert.False(doc.RootElement.TryGetProperty("meterNumber", out _));

        Assert.True(handler.LastRequest!.Headers.TryGetValues("X-ElectroCo-Signature", out var sigValues));
        var signature = Assert.Single(sigValues);
        Assert.Equal(ComputeHmacHex(handler.LastRequestBytes!, TestSecret), signature);
    }

    [Theory]
    [InlineData(250.00, 25000)]
    [InlineData(12.345, 1235)]
    [InlineData(10.005, 1001)]
    public async Task PayAsync_Posts_V2_Contract_With_Exact_Piasters_And_Hmac_Signature(decimal pounds, long expectedPiasters)
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { status = "Success", transactionId = "ELC-V2-TX-99" })
            }));
        var adapter = CreateAdapter(handler);

        var result = await adapter.PayAsync(new BillerPayRequest(
            "PAY-123",
            "ELECTROCO",
            "ELECTRO_BILL",
            pounds,
            new Dictionary<string, string> { ["MeterNumber"] = "MTR-1001" }));

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal("ELC-V2-TX-99", result.BillerTransactionId);
        Assert.Equal("/api/v2/payments", handler.LastRequest?.RequestUri?.AbsolutePath);

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        Assert.Equal("PAY-123", doc.RootElement.GetProperty("clientTxRef").GetString());
        Assert.Equal("MTR-1001", doc.RootElement.GetProperty("accountNumber").GetString());
        Assert.Equal(expectedPiasters, doc.RootElement.GetProperty("amountPiasters").GetInt64());
        Assert.False(doc.RootElement.TryGetProperty("paymentReference", out _));
        Assert.False(doc.RootElement.TryGetProperty("meterNumber", out _));
        Assert.False(doc.RootElement.TryGetProperty("amount", out _));

        Assert.True(handler.LastRequest!.Headers.TryGetValues("X-ElectroCo-Signature", out var sigValues));
        Assert.Equal(ComputeHmacHex(handler.LastRequestBytes!, TestSecret), Assert.Single(sigValues));
    }

    [Fact]
    public async Task PayAsync_Maps_Refusal_Timeout_And_Unreachable()
    {
        var refusedHandler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.UnprocessableEntity)
            {
                Content = JsonContent.Create(new
                {
                    status = "Refused",
                    errorCode = "INVALID_ACCOUNT",
                    reason = "Account number is not registered."
                })
            }));

        var refused = await CreateAdapter(refusedHandler).PayAsync(new BillerPayRequest(
            "PAY-124", "ELECTROCO", "ELECTRO_BILL", 100m,
            new Dictionary<string, string> { ["MeterNumber"] = "BAD-METER" }));
        Assert.Equal(BillerOutcome.Refused, refused.Outcome);
        Assert.Equal("INVALID_ACCOUNT", refused.ErrorCode);

        var slowHandler = new StubHttpMessageHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });
        var timedOut = await CreateAdapter(slowHandler, TimeSpan.FromMilliseconds(50)).PayAsync(new BillerPayRequest(
            "PAY-125", "ELECTROCO", "ELECTRO_BILL", 100m,
            new Dictionary<string, string> { ["MeterNumber"] = "MTR-SLOW" }));
        Assert.Equal(BillerOutcome.Timeout, timedOut.Outcome);

        var unreachableHandler = new StubHttpMessageHandler((_, _) => throw new HttpRequestException("down"));
        var unreachable = await CreateAdapter(unreachableHandler).PayAsync(new BillerPayRequest(
            "PAY-126", "ELECTROCO", "ELECTRO_BILL", 100m,
            new Dictionary<string, string> { ["MeterNumber"] = "MTR-1" }));
        Assert.Equal(BillerOutcome.Refused, unreachable.Outcome);
        Assert.Equal("BILLER_UNREACHABLE", unreachable.ErrorCode);
    }

    [Fact]
    public async Task QueryStatusAsync_Gets_V2_Payment_By_ClientTxRef_With_Hmac_And_Maps_Outcomes()
    {
        var successHandler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { status = "Success", transactionId = "ELC-V2-STAT-1" })
            }));

        var success = await CreateAdapter(successHandler).QueryStatusAsync("PAY-REF-1");
        Assert.Equal(BillerOutcome.Success, success.Outcome);
        Assert.Equal("ELC-V2-STAT-1", success.BillerTransactionId);
        Assert.Equal(HttpMethod.Get, successHandler.LastRequest?.Method);
        Assert.Equal("/api/v2/payments/PAY-REF-1", successHandler.LastRequest?.RequestUri?.AbsolutePath);
        Assert.True(successHandler.LastRequest!.Headers.TryGetValues("X-ElectroCo-Signature", out var sigValues));
        Assert.Equal(
            ComputeHmacHex(Encoding.UTF8.GetBytes("/api/v2/payments/PAY-REF-1"), TestSecret),
            Assert.Single(sigValues));

        var pendingHandler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Accepted)
            {
                Content = JsonContent.Create(new { status = "Pending", errorCode = "PENDING", reason = "Still processing." })
            }));
        var pending = await CreateAdapter(pendingHandler).QueryStatusAsync("PAY-REF-2");
        Assert.Equal(BillerOutcome.Timeout, pending.Outcome);

        var refusedHandler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound)
            {
                Content = JsonContent.Create(new { status = "Refused", errorCode = "NOT_FOUND", reason = "Unknown clientTxRef." })
            }));
        var refused = await CreateAdapter(refusedHandler).QueryStatusAsync("PAY-REF-3");
        Assert.Equal(BillerOutcome.Refused, refused.Outcome);
        Assert.Equal("NOT_FOUND", refused.ErrorCode);
    }
}
