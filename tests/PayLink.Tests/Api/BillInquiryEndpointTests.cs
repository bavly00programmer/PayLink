using System.Net;
using System.Net.Http.Json;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Api.Endpoints;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.ElectroCo;

namespace PayLink.Tests.Api;

public sealed class BillInquiryEndpointTests : IClassFixture<LiveElectroCoApiFactory>
{
    private readonly LiveElectroCoApiFactory _factory;

    public BillInquiryEndpointTests(LiveElectroCoApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Unknown_Service_Returns_404()
    {
        await _factory.EnsureSeededAsync();
        using var client = _factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/bill-inquiries",
            new BillInquiryEndpointRequest(999_999, new Dictionary<string, string> { ["MeterNumber"] = "MTR-100" }));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task Batch_Service_Returns_422()
    {
        var (_, netCoServiceId) = await _factory.EnsureSeededAsync();
        using var client = _factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/bill-inquiries",
            new BillInquiryEndpointRequest(netCoServiceId, new Dictionary<string, string> { ["AccountNumber"] = "ACC-1" }));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Missing_Required_CustomerInput_Returns_422()
    {
        var (electroServiceId, _) = await _factory.EnsureSeededAsync();
        using var client = _factory.CreateClient();

        using var response = await client.PostAsJsonAsync(
            "/bill-inquiries",
            new BillInquiryEndpointRequest(electroServiceId, new Dictionary<string, string>()));

        Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
    }

    [Fact]
    public async Task Disabled_Service_Returns_422()
    {
        var (electroServiceId, _) = await _factory.EnsureSeededAsync();
        using var client = _factory.CreateClient();
        using var adminClient = _factory.CreateClient();
        adminClient.DefaultRequestHeaders.Remove("X-Test-Role");
        adminClient.DefaultRequestHeaders.Add("X-Test-Role", "Admin");

        using (var disable = await adminClient.PatchAsJsonAsync($"/admin/services/{electroServiceId}/status", new SetStatusRequest(false)))
        {
            Assert.Equal(HttpStatusCode.OK, disable.StatusCode);
        }

        try
        {
            using var response = await client.PostAsJsonAsync(
                "/bill-inquiries",
                new BillInquiryEndpointRequest(electroServiceId, new Dictionary<string, string> { ["MeterNumber"] = "MTR-100" }));

            Assert.Equal(HttpStatusCode.UnprocessableEntity, response.StatusCode);
        }
        finally
        {
            using var enable = await adminClient.PatchAsJsonAsync($"/admin/services/{electroServiceId}/status", new SetStatusRequest(true));
            Assert.Equal(HttpStatusCode.OK, enable.StatusCode);
        }
    }

    [Fact]
    public async Task Live_ElectroCo_Inquiry_Returns_BillAmount_FeeAmount_And_TotalAmount()
    {
        var (electroServiceId, _) = await _factory.EnsureSeededAsync();
        _factory.Handler = (request, _) =>
        {
            Assert.Equal("/api/v2/bills/inquiry", request.RequestUri?.AbsolutePath);
            Assert.True(request.Headers.Contains(ElectroCoV2Adapter.SignatureHeaderName));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { status = "Success", amountPiasters = 35000L, transactionId = "ELC-INQ-1" })
            });
        };

        using var client = _factory.CreateClient();
        using var response = await client.PostAsJsonAsync(
            "/bill-inquiries",
            new BillInquiryEndpointRequest(electroServiceId, new Dictionary<string, string> { ["MeterNumber"] = "MTR-350" }));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var body = await response.Content.ReadFromJsonAsync<BillInquiryResponse>();
        Assert.NotNull(body);
        Assert.Equal(electroServiceId, body.BillerServiceId);
        Assert.Equal("ELECTROCO", body.BillerCode);
        Assert.Equal("ELECTRO_BILL", body.ServiceCode);
        Assert.Equal(350.00m, body.BillAmount);
        Assert.Equal(2.50m, body.FeeAmount);
        Assert.Equal(352.50m, body.TotalAmount);
        Assert.Equal("ELC-INQ-1", body.ExternalReference);
    }

    [Fact]
    public async Task Live_Inquiry_And_Post_Payments_Share_Fee_And_Active_Promotion_Zero_Fee()
    {
        var (electroServiceId, _) = await _factory.EnsureSeededAsync();
        var now = DateTimeOffset.UtcNow;

        using var promoFactory = _factory.WithWebHostBuilder(builder =>
        {
            builder.ConfigureAppConfiguration((_, config) =>
                config.AddInMemoryCollection(new Dictionary<string, string?>
                {
                    ["FeesAndCommissions:Promotions:0:BillerCode"] = "ELECTROCO",
                    ["FeesAndCommissions:Promotions:0:StartUtc"] = now.AddMinutes(-10).ToString("O"),
                    ["FeesAndCommissions:Promotions:0:EndUtc"] = now.AddMinutes(10).ToString("O")
                }));
        });

        _factory.Handler = (request, _) =>
        {
            if (request.RequestUri?.AbsolutePath == "/api/v2/bills/inquiry")
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = JsonContent.Create(new { status = "Success", amountPiasters = 35000L })
                });
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = JsonContent.Create(new { status = "Success", transactionId = "ELC-PROMO-1" })
            });
        };

        using var client = promoFactory.CreateClient();
        var input = new Dictionary<string, string> { ["MeterNumber"] = "MTR-PROMO" };

        using var inquiryResponse = await client.PostAsJsonAsync(
            "/bill-inquiries",
            new BillInquiryEndpointRequest(electroServiceId, input));
        Assert.Equal(HttpStatusCode.OK, inquiryResponse.StatusCode);
        var inquiryBody = await inquiryResponse.Content.ReadFromJsonAsync<BillInquiryResponse>();
        Assert.NotNull(inquiryBody);
        Assert.Equal(0.00m, inquiryBody.FeeAmount);
        Assert.Equal(350.00m, inquiryBody.TotalAmount);

        var payRequest = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(
                Guid.NewGuid().ToString("N"),
                electroServiceId,
                inquiryBody.BillAmount,
                input))
        };
        payRequest.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));

        using var payResponse = await client.SendAsync(payRequest);
        Assert.Equal(HttpStatusCode.OK, payResponse.StatusCode);
        var payBody = await payResponse.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(payBody);
        Assert.Equal(inquiryBody.FeeAmount, payBody.FeeAmount);
        Assert.Equal(inquiryBody.TotalAmount, payBody.TotalAmount);
    }
}
