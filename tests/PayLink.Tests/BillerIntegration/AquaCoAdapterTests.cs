using System.Net;
using System.Text;
using System.Xml.Linq;
using Microsoft.Extensions.Options;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.AquaCo;

namespace PayLink.Tests.BillerIntegration;

public sealed class AquaCoAdapterTests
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

    private static AquaCoAdapter CreateAdapter(StubHttpMessageHandler handler, TimeSpan? timeout = null)
    {
        var client = new HttpClient(handler) { BaseAddress = new Uri("http://mock-aquaco:8080") };
        var options = Options.Create(new AquaCoOptions
        {
            BaseUrl = "http://mock-aquaco:8080",
            Timeout = timeout ?? TimeSpan.FromSeconds(9)
        });
        return new AquaCoAdapter(client, options);
    }

    private static HttpResponseMessage XmlResponse(HttpStatusCode statusCode, string xml) =>
        new(statusCode)
        {
            Content = new StringContent(xml, Encoding.UTF8, "text/xml")
        };

    [Fact]
    public async Task InquireAsync_Posts_Soap_Xml_And_Maps_Success_BillAmount()
    {
        const string responseXml = """
            <soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/" xmlns:aq="http://aquaco.example.com/billing">
              <soapenv:Body>
                <aq:InquireBillResponse>
                  <aq:Status>Success</aq:Status>
                  <aq:BillAmount>220.50</aq:BillAmount>
                  <aq:ExternalReference>AQC-INQ-1</aq:ExternalReference>
                </aq:InquireBillResponse>
              </soapenv:Body>
            </soapenv:Envelope>
            """;

        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(XmlResponse(HttpStatusCode.OK, responseXml)));
        var adapter = CreateAdapter(handler);

        var result = await adapter.InquireAsync(new BillInquiryRequest(
            "AQUACO",
            "AQUA_BILL",
            new Dictionary<string, string> { ["AccountNumber"] = "ACC-1001" }));

        Assert.Equal("AQUACO", adapter.BillerCode);
        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal(220.50m, result.BillAmount);
        Assert.Equal("AQC-INQ-1", result.ExternalReference);
        Assert.Equal(HttpMethod.Post, handler.LastRequest?.Method);
        Assert.Equal("/soap/aquaco", handler.LastRequest?.RequestUri?.AbsolutePath);
        Assert.Equal("text/xml", handler.LastRequest?.Content?.Headers.ContentType?.MediaType);

        var doc = XDocument.Parse(handler.LastRequestBody!);
        XNamespace aq = "http://aquaco.example.com/billing";
        Assert.Equal("ACC-1001", doc.Descendants(aq + "AccountNumber").Single().Value);
    }

    [Fact]
    public async Task PayAsync_Posts_Soap_Xml_And_Maps_Success_With_TransactionId()
    {
        const string responseXml = """
            <soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/" xmlns:aq="http://aquaco.example.com/billing">
              <soapenv:Body>
                <aq:PayBillResponse>
                  <aq:Status>Success</aq:Status>
                  <aq:TransactionId>AQC-TX-99</aq:TransactionId>
                </aq:PayBillResponse>
              </soapenv:Body>
            </soapenv:Envelope>
            """;

        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(XmlResponse(HttpStatusCode.OK, responseXml)));
        var adapter = CreateAdapter(handler);

        var result = await adapter.PayAsync(new BillerPayRequest(
            "PAY-123",
            "AQUACO",
            "AQUA_BILL",
            220.50m,
            new Dictionary<string, string> { ["AccountNumber"] = "ACC-1001" }));

        Assert.Equal(BillerOutcome.Success, result.Outcome);
        Assert.Equal("AQC-TX-99", result.BillerTransactionId);
        Assert.Equal("/soap/aquaco", handler.LastRequest?.RequestUri?.AbsolutePath);

        var doc = XDocument.Parse(handler.LastRequestBody!);
        XNamespace aq = "http://aquaco.example.com/billing";
        Assert.Equal("PAY-123", doc.Descendants(aq + "PaymentReference").Single().Value);
        Assert.Equal("ACC-1001", doc.Descendants(aq + "AccountNumber").Single().Value);
        Assert.Equal("220.50", doc.Descendants(aq + "Amount").Single().Value);
    }

    [Fact]
    public async Task PayAsync_Maps_Soap_Fault_To_Refused_With_ErrorCode_And_Reason()
    {
        const string faultXml = """
            <soapenv:Envelope xmlns:soapenv="http://schemas.xmlsoap.org/soap/envelope/" xmlns:aq="http://aquaco.example.com/billing">
              <soapenv:Body>
                <soapenv:Fault>
                  <faultcode>soapenv:Client</faultcode>
                  <faultstring>Paid amount exceeds the outstanding bill amount.</faultstring>
                  <detail>
                    <aq:ErrorCode>OVER_BILL_AMOUNT</aq:ErrorCode>
                  </detail>
                </soapenv:Fault>
              </soapenv:Body>
            </soapenv:Envelope>
            """;

        var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(XmlResponse(HttpStatusCode.UnprocessableEntity, faultXml)));
        var adapter = CreateAdapter(handler);

        var result = await adapter.PayAsync(new BillerPayRequest(
            "PAY-124",
            "AQUACO",
            "AQUA_BILL",
            500.00m,
            new Dictionary<string, string> { ["AccountNumber"] = "ACC-1001" }));

        Assert.Equal(BillerOutcome.Refused, result.Outcome);
        Assert.Equal("OVER_BILL_AMOUNT", result.ErrorCode);
        Assert.Equal("Paid amount exceeds the outstanding bill amount.", result.Reason);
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
            "AQUACO",
            "AQUA_BILL",
            100.00m,
            new Dictionary<string, string> { ["AccountNumber"] = "ACC-SLOW" }));

        Assert.Equal(BillerOutcome.Timeout, timedOut.Outcome);

        using var callerCts = new CancellationTokenSource(TimeSpan.FromMilliseconds(20));
        var longTimeoutAdapter = CreateAdapter(slowHandler, timeout: TimeSpan.FromSeconds(9));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => longTimeoutAdapter.PayAsync(
            new BillerPayRequest(
                "PAY-126",
                "AQUACO",
                "AQUA_BILL",
                100.00m,
                new Dictionary<string, string> { ["AccountNumber"] = "ACC-SLOW" }),
            callerCts.Token));
    }

    [Fact]
    public async Task InquireAsync_Refuses_Missing_AccountNumber_And_Malformed_Xml_And_Unreachable()
    {
        var malformedHandler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(XmlResponse(HttpStatusCode.OK, "not-xml")));
        var adapter = CreateAdapter(malformedHandler);

        var missing = await adapter.InquireAsync(new BillInquiryRequest(
            "AQUACO",
            "AQUA_BILL",
            new Dictionary<string, string>()));

        Assert.Equal(BillerOutcome.Refused, missing.Outcome);
        Assert.Equal("MISSING_ACCOUNT_NUMBER", missing.ErrorCode);

        var malformed = await adapter.InquireAsync(new BillInquiryRequest(
            "AQUACO",
            "AQUA_BILL",
            new Dictionary<string, string> { ["AccountNumber"] = "ACC-1001" }));

        Assert.Equal(BillerOutcome.Refused, malformed.Outcome);
        Assert.Equal("INVALID_RESPONSE", malformed.ErrorCode);

        var unreachableHandler = new StubHttpMessageHandler((_, _) =>
            throw new HttpRequestException("Connection refused"));
        var unreachableAdapter = CreateAdapter(unreachableHandler);

        var unreachable = await unreachableAdapter.PayAsync(new BillerPayRequest(
            "PAY-127",
            "AQUACO",
            "AQUA_BILL",
            100.00m,
            new Dictionary<string, string> { ["AccountNumber"] = "ACC-1001" }));

        Assert.Equal(BillerOutcome.Refused, unreachable.Outcome);
        Assert.Equal("BILLER_UNREACHABLE", unreachable.ErrorCode);
    }
}
