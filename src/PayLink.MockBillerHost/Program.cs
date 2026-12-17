using System.Collections.Concurrent;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using System.Xml.Linq;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddHttpClient("topupnet-callback");
var app = builder.Build();

var mode = (app.Configuration["BILLER_MODE"] ?? "all").Trim().ToLowerInvariant();

app.MapGet("/health", () => Results.Ok(new { status = "ok", biller = mode }));

if (mode is "electroco" or "all")
{
    MapElectroCoV2Routes(app, app.Configuration);
}

if (mode is "aquaco" or "all")
{
    MapAquaCoRoutes(app, app.Configuration);
}

if (mode is "topupnet" or "all")
{
    MapTopUpNetRoutes(app, app.Configuration);
}

app.Run();

static void MapElectroCoV2Routes(IEndpointRouteBuilder app, IConfiguration configuration)
{
    var signingSecret = configuration["ELECTROCO_SIGNING_SECRET"] ?? "dev-electroco-v2-secret";
    var payments = new ConcurrentDictionary<string, ElectroCoV2PaymentRecord>(StringComparer.Ordinal);
    var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web);

    app.MapPost("/api/v2/bills/inquiry", async (HttpRequest httpRequest, CancellationToken ct) =>
    {
        var (isValid, bodyBytes) = await VerifyElectroCoPostSignatureAsync(httpRequest, signingSecret, ct);
        if (!isValid)
        {
            return UnauthorizedElectroCoSignature();
        }

        var request = TryDeserialize<ElectroCoV2InquiryRequest>(bodyBytes, jsonOptions);
        if (request is null)
        {
            return Results.BadRequest(new { status = "Refused", errorCode = "INVALID_JSON", reason = "Malformed JSON request." });
        }

        var outcome = await EvaluateElectroCoOutcomeAsync(request.AccountNumber, amount: null, ct);
        if (outcome is not null) return outcome;

        return Results.Ok(new
        {
            status = "Success",
            amountPiasters = 35000L,
            accountNumber = request.AccountNumber
        });
    });

    app.MapPost("/api/v2/payments", async (HttpRequest httpRequest, CancellationToken ct) =>
    {
        var (isValid, bodyBytes) = await VerifyElectroCoPostSignatureAsync(httpRequest, signingSecret, ct);
        if (!isValid)
        {
            return UnauthorizedElectroCoSignature();
        }

        var request = TryDeserialize<ElectroCoV2PaymentRequest>(bodyBytes, jsonOptions);
        if (request is null)
        {
            return Results.BadRequest(new { status = "Refused", errorCode = "INVALID_JSON", reason = "Malformed JSON request." });
        }

        var outcome = await EvaluateElectroCoOutcomeAsync(
            request.AccountNumber,
            request.AmountPiasters / 100m,
            ct);
        if (outcome is not null) return outcome;

        var key = string.IsNullOrWhiteSpace(request.ClientTxRef) ? Guid.NewGuid().ToString("N") : request.ClientTxRef;
        var record = payments.GetOrAdd(
            key,
            _ => new ElectroCoV2PaymentRecord($"ELC-{Guid.NewGuid():N}"[..16], "Success", null, null));

        return Results.Ok(new
        {
            status = record.Status,
            transactionId = record.TransactionId
        });
    });

    app.MapGet("/api/v2/payments/{clientTxRef}", (HttpRequest httpRequest, string clientTxRef) =>
    {
        var pathBytes = Encoding.UTF8.GetBytes(httpRequest.Path.ToUriComponent());
        if (!VerifyElectroCoSignature(httpRequest, signingSecret, pathBytes))
        {
            return UnauthorizedElectroCoSignature();
        }

        if (!payments.TryGetValue(clientTxRef, out var record))
        {
            return Results.NotFound(new
            {
                status = "Refused",
                errorCode = "NOT_FOUND",
                reason = "ElectroCo payment reference was not found."
            });
        }

        return Results.Ok(new
        {
            status = record.Status,
            transactionId = record.TransactionId,
            errorCode = record.ErrorCode,
            reason = record.Reason
        });
    });
}

static async Task<(bool IsValid, byte[] BodyBytes)> VerifyElectroCoPostSignatureAsync(
    HttpRequest httpRequest,
    string signingSecret,
    CancellationToken ct)
{
    using var ms = new MemoryStream();
    await httpRequest.Body.CopyToAsync(ms, ct);
    var bodyBytes = ms.ToArray();
    return (VerifyElectroCoSignature(httpRequest, signingSecret, bodyBytes), bodyBytes);
}

static bool VerifyElectroCoSignature(HttpRequest httpRequest, string signingSecret, ReadOnlySpan<byte> signedBytes)
{
    var header = httpRequest.Headers["X-ElectroCo-Signature"].FirstOrDefault();
    if (string.IsNullOrWhiteSpace(header))
    {
        return false;
    }

    byte[] providedBytes;
    try
    {
        providedBytes = Convert.FromHexString(header.Trim());
    }
    catch (FormatException)
    {
        return false;
    }

    var expectedBytes = HMACSHA256.HashData(Encoding.UTF8.GetBytes(signingSecret), signedBytes);
    return CryptographicOperations.FixedTimeEquals(expectedBytes, providedBytes);
}

static IResult UnauthorizedElectroCoSignature() =>
    Results.Json(
        new
        {
            status = "Refused",
            errorCode = "INVALID_SIGNATURE",
            reason = "Missing or invalid X-ElectroCo-Signature header."
        },
        statusCode: StatusCodes.Status401Unauthorized);

static T? TryDeserialize<T>(byte[] bodyBytes, JsonSerializerOptions jsonOptions)
{
    try
    {
        return JsonSerializer.Deserialize<T>(bodyBytes, jsonOptions);
    }
    catch (JsonException)
    {
        return default;
    }
}

static async Task<IResult?> EvaluateElectroCoOutcomeAsync(string? meterNumber, decimal? amount, CancellationToken ct)
{
    if (ContainsAny(meterNumber, "SLOW", "TIMEOUT") || amount == 99m)
    {
        await Task.Delay(TimeSpan.FromSeconds(12), ct);
    }

    if (string.IsNullOrWhiteSpace(meterNumber) ||
        ContainsAny(meterNumber, "INVALID", "BAD", "REFUSE") ||
        amount == 13m)
    {
        return Results.UnprocessableEntity(new
        {
            status = "Refused",
            errorCode = "BILLER_REFUSED",
            reason = "ElectroCo refused the request."
        });
    }

    return null;
}

static void MapAquaCoRoutes(IEndpointRouteBuilder app, IConfiguration configuration)
{
    XNamespace soapEnv = "http://schemas.xmlsoap.org/soap/envelope/";
    XNamespace aquaNs = "http://aquaco.example.com/billing";
    const decimal outstandingBillAmount = 220.50m;

    app.MapPost("/soap/aquaco", async (HttpRequest httpRequest, CancellationToken ct) =>
    {
        using var reader = new StreamReader(httpRequest.Body, Encoding.UTF8);
        var rawXml = await reader.ReadToEndAsync(ct);

        XDocument doc;
        try
        {
            doc = XDocument.Parse(rawXml);
        }
        catch (XmlException)
        {
            return SoapFault("INVALID_XML", "Malformed SOAP XML request.", StatusCodes.Status400BadRequest);
        }

        var body = doc.Root?.Element(soapEnv + "Body");
        var inquiry = body?.Element(aquaNs + "InquireBillRequest");
        if (inquiry is not null)
        {
            var accountNumber = inquiry.Element(aquaNs + "AccountNumber")?.Value;
            await ApplyAquaCoLatencyAsync(configuration, accountNumber, amount: null, ct);

            if (ShouldRefuseAquaCo(accountNumber, amount: null))
            {
                return SoapFault("BILLER_REFUSED", "AquaCo refused the inquiry.", StatusCodes.Status422UnprocessableEntity);
            }

            return SoapOk(new XElement(aquaNs + "InquireBillResponse",
                new XElement(aquaNs + "Status", "Success"),
                new XElement(aquaNs + "BillAmount", outstandingBillAmount.ToString("0.00", CultureInfo.InvariantCulture)),
                new XElement(aquaNs + "ExternalReference", $"AQC-INQ-{Guid.NewGuid():N}"[..16])));
        }

        var payment = body?.Element(aquaNs + "PayBillRequest");
        if (payment is not null)
        {
            var accountNumber = payment.Element(aquaNs + "AccountNumber")?.Value;
            var amountParsed = decimal.TryParse(
                payment.Element(aquaNs + "Amount")?.Value,
                NumberStyles.Number,
                CultureInfo.InvariantCulture,
                out var amount);

            await ApplyAquaCoLatencyAsync(configuration, accountNumber, amountParsed ? amount : null, ct);

            if (!amountParsed || amount <= 0)
            {
                return SoapFault("INVALID_AMOUNT", "Invalid payment amount.", StatusCodes.Status422UnprocessableEntity);
            }

            if (amount > outstandingBillAmount)
            {
                return SoapFault(
                    "OVER_BILL_AMOUNT",
                    $"Paid amount exceeds the outstanding bill amount of {outstandingBillAmount.ToString("0.00", CultureInfo.InvariantCulture)}.",
                    StatusCodes.Status422UnprocessableEntity);
            }

            if (ShouldRefuseAquaCo(accountNumber, amount))
            {
                return SoapFault("BILLER_REFUSED", "AquaCo refused the payment.", StatusCodes.Status422UnprocessableEntity);
            }

            return SoapOk(new XElement(aquaNs + "PayBillResponse",
                new XElement(aquaNs + "Status", "Success"),
                new XElement(aquaNs + "TransactionId", $"AQC-{Guid.NewGuid():N}"[..16])));
        }

        return SoapFault("UNKNOWN_OPERATION", "Unsupported AquaCo SOAP operation.", StatusCodes.Status400BadRequest);
    });

    IResult SoapOk(XElement bodyContent)
    {
        var envelope = new XDocument(
            new XElement(soapEnv + "Envelope",
                new XAttribute(XNamespace.Xmlns + "soapenv", soapEnv),
                new XAttribute(XNamespace.Xmlns + "aq", aquaNs),
                new XElement(soapEnv + "Body", bodyContent)));

        return Results.Text(envelope.ToString(SaveOptions.DisableFormatting), "text/xml", Encoding.UTF8);
    }

    IResult SoapFault(string errorCode, string reason, int statusCode)
    {
        var envelope = new XDocument(
            new XElement(soapEnv + "Envelope",
                new XAttribute(XNamespace.Xmlns + "soapenv", soapEnv),
                new XAttribute(XNamespace.Xmlns + "aq", aquaNs),
                new XElement(soapEnv + "Body",
                    new XElement(soapEnv + "Fault",
                        new XElement("faultcode", "soapenv:Client"),
                        new XElement("faultstring", reason),
                        new XElement("detail",
                            new XElement(aquaNs + "ErrorCode", errorCode))))));

        return Results.Text(envelope.ToString(SaveOptions.DisableFormatting), "text/xml", Encoding.UTF8, statusCode);
    }
}

static async Task ApplyAquaCoLatencyAsync(IConfiguration configuration, string? accountNumber, decimal? amount, CancellationToken ct)
{
    if (ContainsAny(accountNumber, "SLOW", "TIMEOUT") || amount == 99m)
    {
        await Task.Delay(TimeSpan.FromSeconds(12), ct);
        return;
    }

    var configuredLatency = configuration["AQUACO_LATENCY_MS"];
    var delayMs = int.TryParse(configuredLatency, out var parsed)
        ? Math.Max(0, parsed)
        : Random.Shared.Next(2000, 4001);

    if (delayMs > 0)
    {
        await Task.Delay(TimeSpan.FromMilliseconds(delayMs), ct);
    }
}

static bool ShouldRefuseAquaCo(string? accountNumber, decimal? amount) =>
    string.IsNullOrWhiteSpace(accountNumber) ||
    ContainsAny(accountNumber, "INVALID", "BAD", "REFUSE") ||
    amount == 13m;

static bool ContainsAny(string? value, params string[] tokens) =>
    !string.IsNullOrWhiteSpace(value) &&
    tokens.Any(t => value.Contains(t, StringComparison.OrdinalIgnoreCase));

static void MapTopUpNetRoutes(IEndpointRouteBuilder app, IConfiguration configuration)
{
    var topUps = new ConcurrentDictionary<string, TopUpNetPaymentRecord>(StringComparer.OrdinalIgnoreCase);

    app.MapPost("/api/v1/topups/inquiry", async (TopUpNetInquiryRequest request, CancellationToken ct) =>
    {
        if (ContainsAny(request.MobileNumber, "SLOW", "TIMEOUT"))
        {
            await Task.Delay(TimeSpan.FromSeconds(12), ct);
        }

        if (string.IsNullOrWhiteSpace(request.MobileNumber) ||
            ContainsAny(request.MobileNumber, "INVALID", "BAD", "REFUSE"))
        {
            return Results.UnprocessableEntity(new
            {
                status = "Refused",
                errorCode = "BILLER_REFUSED",
                reason = "TopUpNet refused the inquiry."
            });
        }

        return Results.Ok(new
        {
            status = "Success",
            billAmount = 50.00m,
            transactionId = $"TOP-INQ-{Guid.NewGuid():N}"[..16]
        });
    });

    app.MapPost("/api/v1/topups", async (
        TopUpNetPaymentRequest request,
        IHttpClientFactory httpClientFactory,
        ILoggerFactory loggerFactory,
        CancellationToken ct) =>
    {
        if (ContainsAny(request.MobileNumber, "SLOW", "TIMEOUT") || request.Amount == 99m)
        {
            await Task.Delay(TimeSpan.FromSeconds(12), ct);
        }

        if (string.IsNullOrWhiteSpace(request.PaymentReference) ||
            string.IsNullOrWhiteSpace(request.MobileNumber) ||
            ContainsAny(request.MobileNumber, "INVALID", "BAD", "REFUSE") ||
            request.Amount <= 0 ||
            request.Amount == 13m)
        {
            return Results.UnprocessableEntity(new
            {
                status = "Refused",
                errorCode = "BILLER_REFUSED",
                reason = "TopUpNet refused the top-up request."
            });
        }

        var transactionId = $"TOP-{Guid.NewGuid():N}"[..16];
        var record = topUps.GetOrAdd(
            request.PaymentReference,
            _ => new TopUpNetPaymentRecord(transactionId, "Accepted", null, null));

        var callbackUrl = configuration["TOPUPNET_CALLBACK_URL"];
        var callbackSecret = configuration["TOPUPNET_CALLBACK_SECRET"] ?? string.Empty;
        var delayMs = int.TryParse(configuration["TOPUPNET_CALLBACK_DELAY_MS"], out var parsed)
            ? Math.Max(0, parsed)
            : 1500;
        var shouldFailCallback = ContainsAny(request.MobileNumber, "FAIL_CALLBACK");

        _ = Task.Run(async () =>
        {
            try
            {
                if (delayMs > 0)
                {
                    await Task.Delay(delayMs);
                }

                var finalStatus = shouldFailCallback ? "Refused" : "Success";
                var errorCode = shouldFailCallback ? "CARRIER_REJECTED" : null;
                var reason = shouldFailCallback ? "Mobile carrier rejected the top-up." : null;
                topUps[request.PaymentReference] = new TopUpNetPaymentRecord(record.TransactionId, finalStatus, errorCode, reason);

                if (string.IsNullOrWhiteSpace(callbackUrl))
                {
                    return;
                }

                var payload = JsonSerializer.Serialize(new
                {
                    externalEventId = $"evt-{Guid.NewGuid():N}",
                    paymentReference = request.PaymentReference,
                    status = finalStatus,
                    transactionId = record.TransactionId,
                    errorCode,
                    reason
                });
                var bodyBytes = Encoding.UTF8.GetBytes(payload);
                var signature = Convert.ToHexStringLower(
                    HMACSHA256.HashData(Encoding.UTF8.GetBytes(callbackSecret), bodyBytes));

                using var client = httpClientFactory.CreateClient("topupnet-callback");
                using var message = new HttpRequestMessage(HttpMethod.Post, callbackUrl)
                {
                    Content = new ByteArrayContent(bodyBytes)
                };
                message.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
                message.Headers.TryAddWithoutValidation("X-Biller-Signature", signature);

                await client.SendAsync(message);
            }
            catch (Exception ex)
            {
                loggerFactory.CreateLogger("TopUpNetMock").LogWarning(ex, "Failed to dispatch TopUpNet mock callback for {PaymentReference}.", request.PaymentReference);
            }
        });

        return Results.Accepted(value: new
        {
            status = "Accepted",
            transactionId = record.TransactionId
        });
    });

    app.MapGet("/api/v1/topups/{paymentReference}", (string paymentReference) =>
    {
        if (!topUps.TryGetValue(paymentReference, out var record))
        {
            return Results.NotFound(new
            {
                status = "Refused",
                errorCode = "NOT_FOUND",
                reason = "Top-up payment reference was not found."
            });
        }

        return Results.Ok(new
        {
            status = record.Status,
            transactionId = record.TransactionId,
            errorCode = record.ErrorCode,
            reason = record.Reason
        });
    });
}

internal sealed record ElectroCoV2InquiryRequest(string? AccountNumber);
internal sealed record ElectroCoV2PaymentRequest(string? ClientTxRef, string? AccountNumber, long AmountPiasters);
internal sealed record ElectroCoV2PaymentRecord(string TransactionId, string Status, string? ErrorCode, string? Reason);
internal sealed record TopUpNetInquiryRequest(string? MobileNumber);
internal sealed record TopUpNetPaymentRequest(string? PaymentReference, string? MobileNumber, decimal Amount);
internal sealed record TopUpNetPaymentRecord(string TransactionId, string Status, string? ErrorCode, string? Reason);

namespace PayLink.MockBillerHost
{
    public sealed class MockBillerHostEntryPoint;
}
