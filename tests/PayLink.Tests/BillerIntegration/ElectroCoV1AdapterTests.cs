using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.ElectroCo;

namespace PayLink.Tests.BillerIntegration;

public sealed class ElectroCoV1AdapterTests
{
    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler)
        : HttpMessageHandler
    {
        public HttpRequestMessage? LastRequest { get; private set; }
        public string? LastRequestBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            LastRequest = request;
            if (request.Content is not null)
            {
                LastRequestBody = await request.Content.ReadAsStringAsync(cancellationToken);
            }

            return await handler(request, cancellationToken);
        }
    }

    private static ElectroCoV1Adapter CreateAdapter(StubHttpMessageHandler handler, TimeSpan? timeout = null)
    {
        var client = new HttpClient(handler) { BaseAddress = new Uri("http://mock-electroco:8080") };
        var options = Options.Create(new ElectroCoOptions
        {
            BaseUrl = "http://mock-electroco:8080",
            Timeout = timeout ?? TimeSpan.FromSeconds(9)
        });
        return new ElectroCoV1Adapter(client, options);
    }

    [Fact]
    public async Task InquireAsync_Posts_MeterNumber_And_Maps_Success_BillAmount()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { status = "Success", billAmount = 350.00m, meterNumber = "MTR-1001" })
            }));
        var adapter = CreateAdapter(handler);

        var result = await adapter.InquireAsync(new BillInquiryRequest(
            "ELECTROCO",
            "ELECTRO_BILL",
            new Dictionary<string, string> { ["MeterNumber"] = "MTR-1001" }));

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal(350.00m, result.BillAmount);
        Assert.Equal(HttpMethod.Post, handler.LastRequest?.Method);
        Assert.Equal("/api/v1/bills/inquiry", handler.LastRequest?.RequestUri?.AbsolutePath);

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        Assert.Equal("MTR-1001", doc.RootElement.GetProperty("meterNumber").GetString());
    }

    [Fact]
    public async Task PayAsync_Posts_Rest_Json_And_Maps_Success_With_TransactionId()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { status = "Success", transactionId = "ELC-TX-99" })
            }));
        var adapter = CreateAdapter(handler);

        var result = await adapter.PayAsync(new BillerPayRequest(
            "PAY-123",
            "ELECTROCO",
            "ELECTRO_BILL",
            250.00m,
            new Dictionary<string, string> { ["MeterNumber"] = "MTR-1001" }));

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal("ELC-TX-99", result.BillerTransactionId);
        Assert.Equal("/api/v1/payments", handler.LastRequest?.RequestUri?.AbsolutePath);

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        Assert.Equal("PAY-123", doc.RootElement.GetProperty("paymentReference").GetString());
        Assert.Equal("MTR-1001", doc.RootElement.GetProperty("meterNumber").GetString());
        Assert.Equal(250.00m, doc.RootElement.GetProperty("amount").GetDecimal());
    }

    [Fact]
    public async Task PayAsync_Maps_Refusal_Response_With_ErrorCode_And_Reason()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.UnprocessableEntity)
            {
                Content = JsonContent.Create(new
                {
                    status = "Refused",
                    errorCode = "INVALID_METER",
                    reason = "Meter number is not registered."
                })
            }));
        var adapter = CreateAdapter(handler);

        var result = await adapter.PayAsync(new BillerPayRequest(
            "PAY-124",
            "ELECTROCO",
            "ELECTRO_BILL",
            100.00m,
            new Dictionary<string, string> { ["MeterNumber"] = "BAD-METER" }));

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
        Assert.Equal("INVALID_METER", result.ErrorCode);
        Assert.Equal("Meter number is not registered.", result.Reason);
    }

    [Fact]
    public async Task PayAsync_Returns_Timeout_On_Internal_Timeout_And_Propagates_Caller_Cancellation()
    {
        var slowHandler = new StubHttpMessageHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new HttpResponseMessage(HttpStatusCode.OK);
        });

        var adapter = CreateAdapter(slowHandler, timeout: TimeSpan.FromMilliseconds(50));

        var timedOut = await adapter.PayAsync(new BillerPayRequest(
            "PAY-125",
            "ELECTROCO",
            "ELECTRO_BILL",
            100.00m,
            new Dictionary<string, string> { ["MeterNumber"] = "MTR-SLOW" }));

        Assert.Equal(BillerOutcome.Timeout, timedOut.Outcome);

        using var callerCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));
        var longTimeoutAdapter = CreateAdapter(slowHandler, timeout: TimeSpan.FromSeconds(9));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => longTimeoutAdapter.PayAsync(
            new BillerPayRequest(
                "PAY-126",
                "ELECTROCO",
                "ELECTRO_BILL",
                100.00m,
                new Dictionary<string, string> { ["MeterNumber"] = "MTR-SLOW" }),
            callerCts.Token));
    }

    [Fact]
    public async Task InquireAsync_Refuses_Missing_MeterNumber_And_Malformed_Json_Response()
    {
        var malformedHandler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("not-json")
            }));
        var adapter = CreateAdapter(malformedHandler);

        var missing = await adapter.InquireAsync(new BillInquiryRequest(
            "ELECTROCO",
            "ELECTRO_BILL",
            new Dictionary<string, string>()));
        Assert.Equal(BillerOutcome.Refused, missing.Outcome);
        Assert.Equal("MISSING_METER_NUMBER", missing.ErrorCode);

        var malformed = await adapter.InquireAsync(new BillInquiryRequest(
            "ELECTROCO",
            "ELECTRO_BILL",
            new Dictionary<string, string> { ["MeterNumber"] = "MTR-1001" }));
        Assert.Equal(BillerOutcome.Refused, malformed.Outcome);
        Assert.Equal("INVALID_RESPONSE", malformed.ErrorCode);
    }

    [Fact]
    public async Task PayAsync_Returns_Refused_When_Biller_Is_Unreachable()
    {
        var unreachableHandler = new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException("Connection refused"));
        var adapter = CreateAdapter(unreachableHandler);

        var result = await adapter.PayAsync(new BillerPayRequest(
            "PAY-127",
            "ELECTROCO",
            "ELECTRO_BILL",
            100.00m,
            new Dictionary<string, string> { ["MeterNumber"] = "MTR-1001" }));

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
        Assert.Equal("BILLER_UNREACHABLE", result.ErrorCode);
    }
}
