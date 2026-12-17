using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PayLink.Modules.BillerIntegration.Application.Billers;

namespace PayLink.Modules.BillerIntegration.Infrastructure.Adapters.ElectroCo;

public sealed class ElectroCoV1Adapter(HttpClient httpClient, IOptions<ElectroCoOptions> options) : IBillerAdapter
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
            "/api/v1/bills/inquiry",
            new ElectroCoInquiryRequest(meterNumber),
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
            "/api/v1/payments",
            new ElectroCoPaymentRequest(request.PaymentReference, meterNumber, request.Amount),
            (statusCode, payload) =>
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
            },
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

    private async Task<TResult> SendAsync<TRequest, TResult>(
        string path,
        TRequest body,
        Func<int, ElectroCoResponsePayload?, TResult> mapResponse,
        TResult timeoutResult,
        TResult unreachableResult,
        CancellationToken callerCt)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(callerCt);
        timeoutCts.CancelAfter(_options.Timeout);

        try
        {
            using var response = await httpClient.PostAsJsonAsync(path, body, JsonOptions, timeoutCts.Token);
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
