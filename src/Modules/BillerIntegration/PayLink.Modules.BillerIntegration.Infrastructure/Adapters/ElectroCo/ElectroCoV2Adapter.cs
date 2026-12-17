using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Options;
using PayLink.Modules.BillerIntegration.Application.Billers;

namespace PayLink.Modules.BillerIntegration.Infrastructure.Adapters.ElectroCo;

public sealed class ElectroCoV2Adapter(HttpClient httpClient, IOptions<ElectroCoOptions> options)
    : IBillerAdapter, IBillerPaymentStatusReader
{
    public const string SignatureHeaderName = "X-ElectroCo-Signature";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);
    private readonly ElectroCoOptions _options = options.Value;

    public string BillerCode => "ELECTROCO";

    public Task<BillInquiryResult> InquireAsync(BillInquiryRequest request, CancellationToken cancellationToken = default)
    {
        if (!TryGetMeterNumber(request.CustomerInput, out var accountNumber))
        {
            return Task.FromResult(new BillInquiryResult(
                BillerOutcome.Refused,
                ErrorCode: "MISSING_METER_NUMBER",
                Reason: "Required customer input 'MeterNumber' is missing."));
        }

        return SendAsync(
            ct => httpClient.SendAsync(
                CreateSignedPostRequest("/api/v2/bills/inquiry", new ElectroCoV2InquiryRequest(accountNumber)),
                ct),
            (statusCode, payload) =>
            {
                if (IsSuccessResponse(statusCode, payload) && payload!.AmountPiasters is not null)
                {
                    return new BillInquiryResult(
                        BillerOutcome.Success,
                        FromPiasters(payload.AmountPiasters.Value),
                        ExternalReference: payload.TransactionId);
                }

                return new BillInquiryResult(
                    BillerOutcome.Refused,
                    ErrorCode: ResolveRefusalErrorCode(statusCode, payload),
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
        if (!TryGetMeterNumber(request.CustomerInput, out var accountNumber))
        {
            return Task.FromResult(new BillerResult(
                BillerOutcome.Refused,
                ErrorCode: "MISSING_METER_NUMBER",
                Reason: "Required customer input 'MeterNumber' is missing."));
        }

        var payload = new ElectroCoV2PaymentRequest(request.PaymentReference, accountNumber, ToPiasters(request.Amount));
        return SendAsync(
            ct => httpClient.SendAsync(CreateSignedPostRequest("/api/v2/payments", payload), ct),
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

        var path = $"/api/v2/payments/{Uri.EscapeDataString(paymentReference)}";
        return SendAsync(
            ct => httpClient.SendAsync(CreateSignedGetRequest(path), ct),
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

    private HttpRequestMessage CreateSignedGetRequest(string path)
    {
        var message = new HttpRequestMessage(HttpMethod.Get, path);
        AddSignatureHeader(message, Encoding.UTF8.GetBytes(path));
        return message;
    }

    private HttpRequestMessage CreateSignedPostRequest<TPayload>(string path, TPayload payload)
    {
        var jsonBytes = JsonSerializer.SerializeToUtf8Bytes(payload, JsonOptions);
        var message = new HttpRequestMessage(HttpMethod.Post, path)
        {
            Content = new ByteArrayContent(jsonBytes)
        };
        message.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
        AddSignatureHeader(message, jsonBytes);
        return message;
    }

    private void AddSignatureHeader(HttpRequestMessage message, ReadOnlySpan<byte> payloadBytes)
    {
        if (string.IsNullOrWhiteSpace(_options.SigningSecret))
        {
            throw new InvalidOperationException("ElectroCo signing secret is required.");
        }

        var signature = Convert.ToHexStringLower(
            HMACSHA256.HashData(Encoding.UTF8.GetBytes(_options.SigningSecret), payloadBytes));
        message.Headers.TryAddWithoutValidation(SignatureHeaderName, signature);
    }

    private static BillerResult MapPaymentResponse(int statusCode, ElectroCoV2ResponsePayload? payload)
    {
        if (IsSuccessResponse(statusCode, payload))
        {
            return new BillerResult(
                BillerOutcome.Success,
                BillerTransactionId: payload!.TransactionId);
        }

        return new BillerResult(
            BillerOutcome.Refused,
            ErrorCode: ResolveRefusalErrorCode(statusCode, payload),
            Reason: payload?.Reason ?? "ElectroCo payment was refused.");
    }

    private static BillerResult MapStatusQueryResponse(int statusCode, ElectroCoV2ResponsePayload? payload)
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
            ErrorCode: ResolveRefusalErrorCode(statusCode, payload),
            Reason: payload?.Reason ?? "ElectroCo payment was refused.");
    }

    private static string ResolveRefusalErrorCode(int statusCode, ElectroCoV2ResponsePayload? payload) =>
        payload?.ErrorCode ?? (statusCode is >= 200 and < 300 ? "INVALID_RESPONSE" : $"HTTP_{statusCode}");

    private static long ToPiasters(decimal amount) =>
        (long)decimal.Round(amount * 100m, 0, MidpointRounding.AwayFromZero);

    private static decimal FromPiasters(long amountPiasters) => amountPiasters / 100m;

    private async Task<TResult> SendAsync<TResult>(
        Func<CancellationToken, Task<HttpResponseMessage>> sendRequest,
        Func<int, ElectroCoV2ResponsePayload?, TResult> mapResponse,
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

    private static bool IsSuccessResponse(int statusCode, ElectroCoV2ResponsePayload? payload) =>
        statusCode is >= 200 and < 300 &&
        payload is not null &&
        string.Equals(payload.Status, "Success", StringComparison.OrdinalIgnoreCase);

    private static async Task<ElectroCoV2ResponsePayload?> TryReadPayloadAsync(HttpContent content, CancellationToken ct)
    {
        try
        {
            return await content.ReadFromJsonAsync<ElectroCoV2ResponsePayload>(JsonOptions, ct);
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

    private sealed record ElectroCoV2InquiryRequest(string AccountNumber);
    private sealed record ElectroCoV2PaymentRequest(string ClientTxRef, string AccountNumber, long AmountPiasters);

    private sealed record ElectroCoV2ResponsePayload(
        string? Status,
        long? AmountPiasters,
        string? TransactionId,
        string? ErrorCode,
        string? Reason);
}
