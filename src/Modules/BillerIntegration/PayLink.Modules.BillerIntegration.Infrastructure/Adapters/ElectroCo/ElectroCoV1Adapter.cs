using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PayLink.Modules.BillerIntegration.Application.Billers;

namespace PayLink.Modules.BillerIntegration.Infrastructure.Adapters.ElectroCo;

public sealed class ElectroCoV1Adapter(HttpClient httpClient, IOptions<ElectroCoOptions> options)
    : IBillerAdapter, IBillerPaymentStatusReader
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ElectroCoOptions _options = options.Value;

    public string BillerCode => "ELECTROCO";

    public Task<BillInquiryResult> InquireAsync(BillInquiryRequest request, CancellationToken cancellationToken = default)
    {
        if (!TryGetMeterNumber(request.CustomerInput, out var meterNumber))
        {
            return Task.FromResult(new BillInquiryResult(
                BillerOutcome.Refused,
                ErrorCode: "MISSING_METER_NUMBER",
                Reason: "Required customer input 'MeterNumber' is missing."));
        }

        return SendAsync(
            ct => httpClient.PostAsJsonAsync("/api/v1/bills/inquiry", new ElectroCoInquiryRequest(meterNumber), JsonOptions, ct),
            (statusCode, payload) =>
            {
                if (IsSuccessResponse(statusCode, payload) && payload!.BillAmount is not null)
                {
                    return new BillInquiryResult(
                        BillerOutcome.Success,
                        payload.BillAmount,
                        ExternalReference: payload.TransactionId);
                }

                return new BillInquiryResult(
                    BillerOutcome.Refused,
                    ErrorCode: payload?.ErrorCode ?? (statusCode is >= 200 and < 300 ? "INVALID_RESPONSE" : $"HTTP_{statusCode}"),
                    Reason: payload?.Reason ?? "ElectroCo inquiry was refused.");
            },
            timeoutResult: new BillInquiryResult(
                BillerOutcome.Timeout,
                ErrorCode: "TIMEOUT",
                Reason: "ElectroCo inquiry timed out."),
            unreachableResult: new BillInquiryResult(
                BillerOutcome.Refused,
                ErrorCode: "BILLER_UNREACHABLE",
                Reason: "ElectroCo is unreachable."),
            cancellationToken);
    }

    public Task<BillerResult> PayAsync(BillerPayRequest request, CancellationToken cancellationToken = default)
    {
        if (!TryGetMeterNumber(request.CustomerInput, out var meterNumber))
        {
            return Task.FromResult(new BillerResult(
                BillerOutcome.Refused,
                ErrorCode: "MISSING_METER_NUMBER",
                Reason: "Required customer input 'MeterNumber' is missing."));
        }

        return SendAsync(
            ct => httpClient.PostAsJsonAsync("/api/v1/payments", new ElectroCoPaymentRequest(request.PaymentReference, meterNumber, request.Amount), JsonOptions, ct),
            MapPaymentResponse,
            timeoutResult: new BillerResult(
                BillerOutcome.Timeout,
                ErrorCode: "TIMEOUT",
                Reason: "ElectroCo payment timed out."),
            unreachableResult: new BillerResult(
                BillerOutcome.Refused,
                ErrorCode: "BILLER_UNREACHABLE",
                Reason: "ElectroCo is unreachable."),
            cancellationToken);
    }

    public Task<BillerResult> QueryStatusAsync(string paymentReference, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(paymentReference))
        {
            throw new ArgumentException("Payment reference is required.", nameof(paymentReference));
        }

        var path = $"/api/v1/payments/{Uri.EscapeDataString(paymentReference)}";
        return SendAsync(
            ct => httpClient.GetAsync(path, ct),
            MapStatusQueryResponse,
            timeoutResult: new BillerResult(
                BillerOutcome.Timeout,
                ErrorCode: "TIMEOUT",
                Reason: "ElectroCo status query timed out."),
            unreachableResult: new BillerResult(
                BillerOutcome.Timeout,
                ErrorCode: "BILLER_UNREACHABLE",
                Reason: "ElectroCo is unreachable during status query."),
            cancellationToken);
    }

    private static BillerResult MapPaymentResponse(int statusCode, ElectroCoResponsePayload? payload)
    {
        if (IsSuccessResponse(statusCode, payload))
        {
            return new BillerResult(
                BillerOutcome.Success,
                BillerTransactionId: payload!.TransactionId);
        }

        return new BillerResult(
            BillerOutcome.Refused,
            ErrorCode: payload?.ErrorCode ?? (statusCode is >= 200 and < 300 ? "INVALID_RESPONSE" : $"HTTP_{statusCode}"),
            Reason: payload?.Reason ?? "ElectroCo payment was refused.");
    }

    private static BillerResult MapStatusQueryResponse(int statusCode, ElectroCoResponsePayload? payload)
    {
        if (IsSuccessResponse(statusCode, payload))
        {
            return new BillerResult(
                BillerOutcome.Success,
                BillerTransactionId: payload!.TransactionId);
        }

        if (statusCode >= 500 ||
            string.Equals(payload?.Status, "Pending", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(payload?.Status, "Unknown", StringComparison.OrdinalIgnoreCase))
        {
            return new BillerResult(
                BillerOutcome.Timeout,
                ErrorCode: payload?.ErrorCode ?? $"HTTP_{statusCode}",
                Reason: payload?.Reason ?? "ElectroCo payment status is still pending.");
        }

        return new BillerResult(
            BillerOutcome.Refused,
            ErrorCode: payload?.ErrorCode ?? (statusCode is >= 200 and < 300 ? "INVALID_RESPONSE" : $"HTTP_{statusCode}"),
            Reason: payload?.Reason ?? "ElectroCo payment was refused.");
    }

    private async Task<TResult> SendAsync<TResult>(
        Func<CancellationToken, Task<HttpResponseMessage>> sendRequest,
        Func<int, ElectroCoResponsePayload?, TResult> mapResponse,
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

    private static bool IsSuccessResponse(int statusCode, ElectroCoResponsePayload? payload) =>
        statusCode is >= 200 and < 300 &&
        payload is not null &&
        string.Equals(payload.Status, "Success", StringComparison.OrdinalIgnoreCase);

    private static async Task<ElectroCoResponsePayload?> TryReadPayloadAsync(HttpContent content, CancellationToken ct)
    {
        try
        {
            return await content.ReadFromJsonAsync<ElectroCoResponsePayload>(JsonOptions, ct);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    private static bool TryGetMeterNumber(IReadOnlyDictionary<string, string> input, out string meterNumber)
    {
        foreach (var kvp in input)
        {
            if (string.Equals(kvp.Key, "MeterNumber", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(kvp.Value))
            {
                meterNumber = kvp.Value.Trim();
                return true;
            }
        }

        meterNumber = string.Empty;
        return false;
    }

    private sealed record ElectroCoInquiryRequest(string MeterNumber);
    private sealed record ElectroCoPaymentRequest(string PaymentReference, string MeterNumber, decimal Amount);
    private sealed record ElectroCoResponsePayload(
        string? Status,
        decimal? BillAmount,
        string? TransactionId,
        string? ErrorCode,
        string? Reason);
}
