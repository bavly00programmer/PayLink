using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PayLink.Modules.BillerIntegration.Application.Billers;

namespace PayLink.Modules.BillerIntegration.Infrastructure.Adapters.TopUpNet;

public sealed class TopUpNetAdapter(HttpClient httpClient, IOptions<TopUpNetOptions> options)
    : IBillerAdapter, IBillerPaymentStatusReader
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly TopUpNetOptions _options = options.Value;

    public string BillerCode => "TOPUPNET";

    public Task<BillInquiryResult> InquireAsync(BillInquiryRequest request, CancellationToken cancellationToken = default)
    {
        if (!TryGetMobileNumber(request.CustomerInput, out var mobileNumber))
        {
            return Task.FromResult(new BillInquiryResult(
                BillerOutcome.Refused,
                ErrorCode: "MISSING_MOBILE_NUMBER",
                Reason: "Required customer input 'MobileNumber' is missing."));
        }

        return SendAsync(
            ct => httpClient.PostAsJsonAsync("/api/v1/topups/inquiry", new TopUpNetInquiryRequest(mobileNumber), JsonOptions, ct),
            (statusCode, payload) =>
            {
                if (IsSuccessStatus(statusCode, payload) && payload!.BillAmount is not null)
                {
                    return new BillInquiryResult(
                        BillerOutcome.Success,
                        payload.BillAmount,
                        ExternalReference: payload.TransactionId);
                }

                return new BillInquiryResult(
                    BillerOutcome.Refused,
                    ErrorCode: payload?.ErrorCode ?? (statusCode is >= 200 and < 300 ? "INVALID_RESPONSE" : $"HTTP_{statusCode}"),
                    Reason: payload?.Reason ?? "TopUpNet inquiry was refused.");
            },
            timeoutResult: new BillInquiryResult(
                BillerOutcome.Timeout,
                ErrorCode: "TIMEOUT",
                Reason: "TopUpNet inquiry timed out."),
            unreachableResult: new BillInquiryResult(
                BillerOutcome.Refused,
                ErrorCode: "BILLER_UNREACHABLE",
                Reason: "TopUpNet is unreachable."),
            cancellationToken);
    }

    public Task<BillerResult> PayAsync(BillerPayRequest request, CancellationToken cancellationToken = default)
    {
        if (!TryGetMobileNumber(request.CustomerInput, out var mobileNumber))
        {
            return Task.FromResult(new BillerResult(
                BillerOutcome.Refused,
                ErrorCode: "MISSING_MOBILE_NUMBER",
                Reason: "Required customer input 'MobileNumber' is missing."));
        }

        return SendAsync(
            ct => httpClient.PostAsJsonAsync(
                "/api/v1/topups",
                new TopUpNetPaymentRequest(request.PaymentReference, mobileNumber, request.Amount),
                JsonOptions,
                ct),
            MapPaymentResponse,
            timeoutResult: new BillerResult(
                BillerOutcome.Timeout,
                ErrorCode: "TIMEOUT",
                Reason: "TopUpNet payment timed out."),
            unreachableResult: new BillerResult(
                BillerOutcome.Refused,
                ErrorCode: "BILLER_UNREACHABLE",
                Reason: "TopUpNet is unreachable."),
            cancellationToken);
    }

    public Task<BillerResult> QueryStatusAsync(string paymentReference, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(paymentReference))
        {
            throw new ArgumentException("Payment reference is required.", nameof(paymentReference));
        }

        var path = $"/api/v1/topups/{Uri.EscapeDataString(paymentReference)}";
        return SendAsync(
            ct => httpClient.GetAsync(path, ct),
            MapStatusQueryResponse,
            timeoutResult: new BillerResult(
                BillerOutcome.Timeout,
                ErrorCode: "TIMEOUT",
                Reason: "TopUpNet status query timed out."),
            unreachableResult: new BillerResult(
                BillerOutcome.Timeout,
                ErrorCode: "BILLER_UNREACHABLE",
                Reason: "TopUpNet is unreachable during status query."),
            cancellationToken);
    }

    private async Task<TResult> SendAsync<TResult>(
        Func<CancellationToken, Task<HttpResponseMessage>> sendRequest,
        Func<int, TopUpNetResponsePayload?, TResult> mapResponse,
        TResult timeoutResult,
        TResult unreachableResult,
        CancellationToken callerCt)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(callerCt);
        timeoutCts.CancelAfter(_options.Timeout);

        try
        {
            using var response = await sendRequest(timeoutCts.Token);
            var payload = await TryReadPayloadAsync(response.Content, timeoutCts.Token);
            return mapResponse((int)response.StatusCode, payload);
        }
        catch (OperationCanceledException) when (!callerCt.IsCancellationRequested)
        {
            return timeoutResult;
        }
        catch (HttpRequestException)
        {
            return unreachableResult;
        }
    }

    private static BillerResult MapPaymentResponse(int statusCode, TopUpNetResponsePayload? payload)
    {
        if (statusCode == (int)HttpStatusCode.Accepted ||
            (statusCode is >= 200 and < 300 && string.Equals(payload?.Status, "Accepted", StringComparison.OrdinalIgnoreCase)))
        {
            return new BillerResult(
                BillerOutcome.Accepted,
                BillerTransactionId: payload?.TransactionId);
        }

        if (IsSuccessStatus(statusCode, payload))
        {
            return new BillerResult(
                BillerOutcome.Success,
                BillerTransactionId: payload?.TransactionId);
        }

        return new BillerResult(
            BillerOutcome.Refused,
            ErrorCode: payload?.ErrorCode ?? (statusCode is >= 200 and < 300 ? "INVALID_RESPONSE" : $"HTTP_{statusCode}"),
            Reason: payload?.Reason ?? "TopUpNet payment was refused.");
    }

    private static BillerResult MapStatusQueryResponse(int statusCode, TopUpNetResponsePayload? payload)
    {
        if (statusCode == (int)HttpStatusCode.Accepted ||
            (statusCode is >= 200 and < 300 && string.Equals(payload?.Status, "Accepted", StringComparison.OrdinalIgnoreCase)))
        {
            return new BillerResult(
                BillerOutcome.Accepted,
                BillerTransactionId: payload?.TransactionId);
        }

        if (IsSuccessStatus(statusCode, payload))
        {
            return new BillerResult(
                BillerOutcome.Success,
                BillerTransactionId: payload?.TransactionId);
        }

        if (statusCode >= 500 ||
            string.Equals(payload?.Status, "Pending", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(payload?.Status, "Unknown", StringComparison.OrdinalIgnoreCase))
        {
            return new BillerResult(
                BillerOutcome.Timeout,
                ErrorCode: payload?.ErrorCode ?? $"HTTP_{statusCode}",
                Reason: payload?.Reason ?? "TopUpNet payment status is still pending.");
        }

        return new BillerResult(
            BillerOutcome.Refused,
            ErrorCode: payload?.ErrorCode ?? (statusCode is >= 200 and < 300 ? "INVALID_RESPONSE" : $"HTTP_{statusCode}"),
            Reason: payload?.Reason ?? "TopUpNet payment was refused.");
    }

    private static bool IsSuccessStatus(int statusCode, TopUpNetResponsePayload? payload) =>
        statusCode is >= 200 and < 300 &&
        string.Equals(payload?.Status, "Success", StringComparison.OrdinalIgnoreCase);

    private static bool TryGetMobileNumber(IReadOnlyDictionary<string, string> customerInput, out string mobileNumber)
    {
        foreach (var (key, value) in customerInput)
        {
            if (string.Equals(key, "MobileNumber", StringComparison.OrdinalIgnoreCase) && !string.IsNullOrWhiteSpace(value))
            {
                mobileNumber = value.Trim();
                return true;
            }
        }

        mobileNumber = string.Empty;
        return false;
    }

    private static async Task<TopUpNetResponsePayload?> TryReadPayloadAsync(HttpContent content, CancellationToken cancellationToken)
    {
        try
        {
            return await content.ReadFromJsonAsync<TopUpNetResponsePayload>(JsonOptions, cancellationToken);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private sealed record TopUpNetInquiryRequest(string MobileNumber);

    private sealed record TopUpNetPaymentRequest(string PaymentReference, string MobileNumber, decimal Amount);

    private sealed record TopUpNetResponsePayload(
        string? Status,
        decimal? BillAmount,
        string? TransactionId,
        string? ErrorCode,
        string? Reason);
}
