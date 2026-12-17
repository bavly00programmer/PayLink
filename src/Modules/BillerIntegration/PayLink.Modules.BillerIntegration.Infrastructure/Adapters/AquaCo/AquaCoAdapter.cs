using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Microsoft.Extensions.Options;
using PayLink.Modules.BillerIntegration.Application.Billers;

namespace PayLink.Modules.BillerIntegration.Infrastructure.Adapters.AquaCo;

public sealed class AquaCoAdapter(HttpClient httpClient, IOptions<AquaCoOptions> options) : IBillerAdapter
{
    private static readonly XNamespace SoapEnv = "http://schemas.xmlsoap.org/soap/envelope/";
    private static readonly XNamespace AquaNs = "http://aquaco.example.com/billing";

    private readonly AquaCoOptions _options = options.Value;

    public string BillerCode => "AQUACO";

    public Task<BillInquiryResult> InquireAsync(BillInquiryRequest request, CancellationToken cancellationToken = default)
    {
        if (!TryGetAccountNumber(request.CustomerInput, out var accountNumber))
        {
            return Task.FromResult(new BillInquiryResult(
                BillerOutcome.Refused,
                ErrorCode: "MISSING_ACCOUNT_NUMBER",
                Reason: "Required customer input 'AccountNumber' is missing."));
        }

        var body = new XElement(AquaNs + "InquireBillRequest",
            new XElement(AquaNs + "AccountNumber", accountNumber));

        return SendSoapAsync(
            "InquireBill",
            body,
            (statusCode, soapBody) =>
            {
                if (TryExtractFault(soapBody, out var faultCode, out var faultReason))
                {
                    return new BillInquiryResult(
                        BillerOutcome.Refused,
                        ErrorCode: faultCode,
                        Reason: faultReason);
                }

                var responseElement = soapBody?.Element(AquaNs + "InquireBillResponse");
                if (IsSuccessResponse(statusCode, responseElement) &&
                    decimal.TryParse(
                        responseElement!.Element(AquaNs + "BillAmount")?.Value,
                        NumberStyles.Number,
                        CultureInfo.InvariantCulture,
                        out var billAmount))
                {
                    return new BillInquiryResult(
                        BillerOutcome.Success,
                        billAmount,
                        ExternalReference: responseElement.Element(AquaNs + "ExternalReference")?.Value);
                }

                return MapRefusedInquiry(statusCode, responseElement);
            },
            timeoutResult: new BillInquiryResult(
                BillerOutcome.Timeout,
                ErrorCode: "TIMEOUT",
                Reason: "AquaCo inquiry timed out."),
            unreachableResult: new BillInquiryResult(
                BillerOutcome.Refused,
                ErrorCode: "BILLER_UNREACHABLE",
                Reason: "AquaCo is unreachable."),
            cancellationToken);
    }

    public Task<BillerResult> PayAsync(BillerPayRequest request, CancellationToken cancellationToken = default)
    {
        if (!TryGetAccountNumber(request.CustomerInput, out var accountNumber))
        {
            return Task.FromResult(new BillerResult(
                BillerOutcome.Refused,
                ErrorCode: "MISSING_ACCOUNT_NUMBER",
                Reason: "Required customer input 'AccountNumber' is missing."));
        }

        var body = new XElement(AquaNs + "PayBillRequest",
            new XElement(AquaNs + "PaymentReference", request.PaymentReference),
            new XElement(AquaNs + "AccountNumber", accountNumber),
            new XElement(AquaNs + "Amount", request.Amount.ToString("0.00", CultureInfo.InvariantCulture)));

        return SendSoapAsync(
            "PayBill",
            body,
            (statusCode, soapBody) =>
            {
                if (TryExtractFault(soapBody, out var faultCode, out var faultReason))
                {
                    return new BillerResult(
                        BillerOutcome.Refused,
                        ErrorCode: faultCode,
                        Reason: faultReason);
                }

                var responseElement = soapBody?.Element(AquaNs + "PayBillResponse");
                if (IsSuccessResponse(statusCode, responseElement))
                {
                    return new BillerResult(
                        BillerOutcome.Success,
                        BillerTransactionId: responseElement!.Element(AquaNs + "TransactionId")?.Value);
                }

                return new BillerResult(
                    BillerOutcome.Refused,
                    ErrorCode: responseElement?.Element(AquaNs + "ErrorCode")?.Value
                        ?? (statusCode is >= 200 and < 300 ? "INVALID_RESPONSE" : $"HTTP_{statusCode}"),
                    Reason: responseElement?.Element(AquaNs + "Reason")?.Value
                        ?? "AquaCo payment was refused.");
            },
            timeoutResult: new BillerResult(
                BillerOutcome.Timeout,
                ErrorCode: "TIMEOUT",
                Reason: "AquaCo payment timed out."),
            unreachableResult: new BillerResult(
                BillerOutcome.Refused,
                ErrorCode: "BILLER_UNREACHABLE",
                Reason: "AquaCo is unreachable."),
            cancellationToken);
    }

    private async Task<TResult> SendSoapAsync<TResult>(
        string soapAction,
        XElement bodyElement,
        Func<int, XElement?, TResult> mapResponse,
        TResult timeoutResult,
        TResult unreachableResult,
        CancellationToken callerCt)
    {
        using var timeoutCts = CancellationTokenSource.CreateLinkedTokenSource(callerCt);
        timeoutCts.CancelAfter(_options.Timeout);

        var envelope = new XDocument(
            new XElement(SoapEnv + "Envelope",
                new XAttribute(XNamespace.Xmlns + "soapenv", SoapEnv),
                new XAttribute(XNamespace.Xmlns + "aq", AquaNs),
                new XElement(SoapEnv + "Header"),
                new XElement(SoapEnv + "Body", bodyElement)));

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "/soap/aquaco")
            {
                Content = new StringContent(envelope.ToString(SaveOptions.DisableFormatting), Encoding.UTF8, "text/xml")
            };
            request.Headers.Add("SOAPAction", $"\"http://aquaco.example.com/billing/{soapAction}\"");

            using var response = await httpClient.SendAsync(request, timeoutCts.Token);
            var xml = await response.Content.ReadAsStringAsync(timeoutCts.Token);
            var soapBody = TryParseSoapBody(xml);
            return mapResponse((int)response.StatusCode, soapBody);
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

    private static XElement? TryParseSoapBody(string xml)
    {
        if (string.IsNullOrWhiteSpace(xml))
        {
            return null;
        }

        try
        {
            var doc = XDocument.Parse(xml);
            return doc.Root?.Element(SoapEnv + "Body");
        }
        catch (XmlException)
        {
            return null;
        }
    }

    private static bool TryExtractFault(XElement? soapBody, out string errorCode, out string reason)
    {
        var fault = soapBody?.Element(SoapEnv + "Fault");
        if (fault is null)
        {
            errorCode = string.Empty;
            reason = string.Empty;
            return false;
        }

        errorCode = fault.Element("detail")?.Element(AquaNs + "ErrorCode")?.Value
            ?? fault.Element("faultcode")?.Value
            ?? "SOAP_FAULT";
        reason = fault.Element("faultstring")?.Value ?? "AquaCo returned a SOAP fault.";
        return true;
    }

    private static bool IsSuccessResponse(int statusCode, XElement? responseElement) =>
        statusCode is >= 200 and < 300 &&
        responseElement is not null &&
        string.Equals(responseElement.Element(AquaNs + "Status")?.Value, "Success", StringComparison.OrdinalIgnoreCase);

    private static BillInquiryResult MapRefusedInquiry(int statusCode, XElement? responseElement) =>
        new(
            BillerOutcome.Refused,
            ErrorCode: responseElement?.Element(AquaNs + "ErrorCode")?.Value
                ?? (statusCode is >= 200 and < 300 ? "INVALID_RESPONSE" : $"HTTP_{statusCode}"),
            Reason: responseElement?.Element(AquaNs + "Reason")?.Value
                ?? "AquaCo inquiry was refused.");

    private static bool TryGetAccountNumber(IReadOnlyDictionary<string, string> input, out string accountNumber)
    {
        foreach (var kvp in input)
        {
            if (string.Equals(kvp.Key, "AccountNumber", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(kvp.Value))
            {
                accountNumber = kvp.Value.Trim();
                return true;
            }
        }

        accountNumber = string.Empty;
        return false;
    }
}
