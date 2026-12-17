using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var mode = (app.Configuration["BILLER_MODE"] ?? "all").Trim().ToLowerInvariant();

app.MapGet("/health", () => Results.Ok(new { status = "ok", biller = mode }));

if (mode is "electroco" or "all")
{
    MapElectroCoV1Routes(app);
}

if (mode is "aquaco" or "all")
{
    MapAquaCoRoutes(app, app.Configuration);
}

app.Run();

static void MapElectroCoV1Routes(IEndpointRouteBuilder app)
{
    app.MapPost("/api/v1/bills/inquiry", async (ElectroCoInquiryRequest request, CancellationToken ct) =>
    {
        var outcome = await EvaluateElectroCoOutcomeAsync(request.MeterNumber, amount: null, ct);
        if (outcome is not null) return outcome;

        return Results.Ok(new
        {
            status = "Success",
            billAmount = 350.00m,
            meterNumber = request.MeterNumber
        });
    });

    app.MapPost("/api/v1/payments", async (ElectroCoPaymentRequest request, CancellationToken ct) =>
    {
        var outcome = await EvaluateElectroCoOutcomeAsync(request.MeterNumber, request.Amount, ct);
        if (outcome is not null) return outcome;

        return Results.Ok(new
        {
            status = "Success",
            transactionId = $"ELC-{Guid.NewGuid():N}"[..16]
        });
    });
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

internal sealed record ElectroCoInquiryRequest(string? MeterNumber);
internal sealed record ElectroCoPaymentRequest(string? PaymentReference, string? MeterNumber, decimal Amount);

namespace PayLink.MockBillerHost
{
    public sealed class MockBillerHostEntryPoint;
}
