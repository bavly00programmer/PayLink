using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.TopUpNet;

namespace PayLink.Tests.BillerIntegration;

public sealed class TopUpNetAdapterTests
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

    private static TopUpNetAdapter CreateAdapter(StubHttpMessageHandler handler, TimeSpan? timeout = null)
    {
        var client = new HttpClient(handler) { BaseAddress = new Uri("http://mock-topupnet:8080") };
        var options = Options.Create(new TopUpNetOptions
        {
            BaseUrl = "http://mock-topupnet:8080",
            Timeout = timeout ?? TimeSpan.FromSeconds(9)
        });
        return new TopUpNetAdapter(client, options);
    }

    [Fact]
    public async Task PayAsync_Posts_MobileNumber_And_Maps_202_Accepted_To_BillerOutcome_Accepted()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Accepted)
            {
                Content = JsonContent.Create(new { status = "Accepted", transactionId = "TOP-TX-101" })
            }));
        var adapter = CreateAdapter(handler);

        var result = await adapter.PayAsync(new BillerPayRequest(
            "PAY-TOP-1",
            "TOPUPNET",
            "TOPUP_MOBILE",
            50.00m,
            new Dictionary<string, string> { ["MobileNumber"] = "01012345678" }));

        Assert.Equal(BillerOutcome.Accepted, result.Outcome);
        Assert.Equal("TOP-TX-101", result.BillerTransactionId);
        Assert.Equal(HttpMethod.Post, handler.LastRequest?.Method);
        Assert.Equal("/api/v1/topups", handler.LastRequest?.RequestUri?.AbsolutePath);

        using var doc = JsonDocument.Parse(handler.LastRequestBody!);
        Assert.Equal("PAY-TOP-1", doc.RootElement.GetProperty("paymentReference").GetString());
        Assert.Equal("01012345678", doc.RootElement.GetProperty("mobileNumber").GetString());
        Assert.Equal(50.00m, doc.RootElement.GetProperty("amount").GetDecimal());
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
                    errorCode = "INVALID_MOBILE",
                    reason = "Mobile number is not active."
                })
            }));
        var adapter = CreateAdapter(handler);

        var result = await adapter.PayAsync(new BillerPayRequest(
            "PAY-TOP-2",
            "TOPUPNET",
            "TOPUP_MOBILE",
            50.00m,
            new Dictionary<string, string> { ["MobileNumber"] = "01000000000" }));

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
        Assert.Equal("INVALID_MOBILE", result.ErrorCode);
        Assert.Equal("Mobile number is not active.", result.Reason);
    }

    [Fact]
    public async Task PayAsync_Returns_Refused_When_MobileNumber_Is_Missing()
    {
        var handler = new StubHttpMessageHandler((_, _) => throw new InvalidOperationException("Should not call HTTP."));
        var adapter = CreateAdapter(handler);

        var result = await adapter.PayAsync(new BillerPayRequest(
            "PAY-TOP-3",
            "TOPUPNET",
            "TOPUP_MOBILE",
            50.00m,
            new Dictionary<string, string>()));

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
        Assert.Equal("MISSING_MOBILE_NUMBER", result.ErrorCode);
    }

    [Fact]
    public async Task PayAsync_Returns_Timeout_On_Internal_Timeout_And_Propagates_Caller_Cancellation()
    {
        var slowHandler = new StubHttpMessageHandler(async (_, ct) =>
        {
            await Task.Delay(TimeSpan.FromSeconds(5), ct);
            return new HttpResponseMessage(HttpStatusCode.Accepted);
        });

        var adapter = CreateAdapter(slowHandler, timeout: TimeSpan.FromMilliseconds(50));
        var timeoutResult = await adapter.PayAsync(new BillerPayRequest(
            "PAY-TOP-4",
            "TOPUPNET",
            "TOPUP_MOBILE",
            50.00m,
            new Dictionary<string, string> { ["MobileNumber"] = "01012345678" }));

        Assert.Equal(BillerOutcome.Timeout, timeoutResult.Outcome);
        Assert.Equal("TIMEOUT", timeoutResult.ErrorCode);

        using var callerCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(30));
        var longTimeoutAdapter = CreateAdapter(slowHandler, timeout: TimeSpan.FromSeconds(10));
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            longTimeoutAdapter.PayAsync(
                new BillerPayRequest(
                    "PAY-TOP-5",
                    "TOPUPNET",
                    "TOPUP_MOBILE",
                    50.00m,
                    new Dictionary<string, string> { ["MobileNumber"] = "01012345678" }),
                callerCts.Token));
    }

    [Fact]
    public async Task InquireAsync_Posts_MobileNumber_And_Maps_Success_BillAmount()
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { status = "Success", billAmount = 100.00m, transactionId = "TOP-INQ-1" })
            }));
        var adapter = CreateAdapter(handler);

        var result = await adapter.InquireAsync(new BillInquiryRequest(
            "TOPUPNET",
            "TOPUP_MOBILE",
            new Dictionary<string, string> { ["MobileNumber"] = "01012345678" }));

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal(100.00m, result.BillAmount);
        Assert.Equal("TOP-INQ-1", result.ExternalReference);
        Assert.Equal("/api/v1/topups/inquiry", handler.LastRequest?.RequestUri?.AbsolutePath);
    }

    [Theory]
    [InlineData("Success", BillerOutcome.Success, null, null)]
    [InlineData("Accepted", BillerOutcome.Accepted, null, null)]
    [InlineData("Refused", BillerOutcome.Refused, "TOPUP_FAILED", "Carrier rejected top-up.")]
    public async Task QueryStatusAsync_Maps_TopUp_Status_Response(
        string status,
        BillerOutcome expectedOutcome,
        string? errorCode,
        string? reason)
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new
                {
                    status,
                    transactionId = "TOP-TX-200",
                    errorCode,
                    reason
                })
            }));
        IBillerPaymentStatusReader adapter = CreateAdapter(handler);

        var result = await adapter.QueryStatusAsync("PAY-TOP-99");

        Assert.Equal(expectedOutcome, result.Outcome);
        Assert.Equal(HttpMethod.Get, handler.LastRequest?.Method);
        Assert.Equal("/api/v1/topups/PAY-TOP-99", handler.LastRequest?.RequestUri?.AbsolutePath);
        if (expectedOutcome == BillerOutcome.Refused)
        {
            Assert.Equal(errorCode, result.ErrorCode);
            Assert.Equal(reason, result.Reason);
        }
        else
        {
            Assert.Equal("TOP-TX-200", result.BillerTransactionId);
        }
    }

    [Theory]
    [InlineData(HttpStatusCode.InternalServerError, null)]
    [InlineData(HttpStatusCode.ServiceUnavailable, null)]
    [InlineData(HttpStatusCode.OK, "Pending")]
    [InlineData(HttpStatusCode.OK, "Unknown")]
    public async Task QueryStatusAsync_Maps_Transient_5xx_And_Pending_To_Timeout(
        HttpStatusCode httpStatus,
        string? status)
    {
        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(httpStatus)
            {
                Content = JsonContent.Create(new
                {
                    status,
                    errorCode = httpStatus >= HttpStatusCode.InternalServerError ? "GATEWAY_ERROR" : null,
                    reason = "TopUpNet is temporarily unavailable."
                })
            }));
        IBillerPaymentStatusReader adapter = CreateAdapter(handler);

        var result = await adapter.QueryStatusAsync("PAY-TOP-500");

        Assert.Equal(BillerOutcome.Timeout, result.Outcome);
    }
}
