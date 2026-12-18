using System.Net;
using System.Net.Http.Json;
using PayLink.Api.Endpoints;

namespace PayLink.Tests.PaymentProcessing;

public sealed class PaymentQueryEndpointTests : IClassFixture<PaymentApiFactory>
{
    private readonly HttpClient _client;

    public PaymentQueryEndpointTests(PaymentApiFactory factory)
    {
        factory.EnsureDatabase();
        _client = factory.CreateAgentClient();
    }

    private async Task<PaymentResponse> CreatePaymentAsync(decimal amount)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(Guid.NewGuid().ToString("N"), 1, amount))
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));

        using var response = await _client.SendAsync(request);
        var body = await response.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(body);
        return body;
    }

    [Fact]
    public async Task Existing_Payment_Can_Be_Fetched_By_Reference_With_Its_History()
    {
        var created = await CreatePaymentAsync(100m);

        using var response = await _client.GetAsync($"/payments/{created.Reference}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var fetched = await response.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(fetched);
        Assert.Equal(created.Reference, fetched.Reference);
        Assert.Equal("Completed", fetched.Status);
        Assert.Equal("Initiated", fetched.History[0].Status);
        Assert.Equal("Completed", fetched.History[^1].Status);
    }

    [Fact]
    public async Task Unknown_Reference_Returns_Not_Found()
    {
        using var response = await _client.GetAsync("/payments/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
