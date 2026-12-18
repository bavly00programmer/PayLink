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
        Assert.Null(fetched.FailureReason);
        Assert.False(string.IsNullOrWhiteSpace(fetched.BillerName));
        Assert.False(string.IsNullOrWhiteSpace(fetched.ServiceName));
    }

    [Fact]
    public async Task Failed_And_Unknown_Payments_Expose_FailureReason_And_Biller_Labels_Across_Endpoints()
    {
        var failed = await CreatePaymentAsync(13m); // simulated biller refuses amount 13
        Assert.Equal("Failed", failed.Status);
        Assert.False(string.IsNullOrWhiteSpace(failed.FailureReason));
        Assert.False(string.IsNullOrWhiteSpace(failed.BillerName));
        Assert.False(string.IsNullOrWhiteSpace(failed.ServiceName));

        var unknown = await CreatePaymentAsync(99m); // simulated biller times out on amount 99
        Assert.Equal("Unknown", unknown.Status);
        Assert.False(string.IsNullOrWhiteSpace(unknown.FailureReason));
        Assert.Equal(failed.BillerName, unknown.BillerName);
        Assert.Equal(failed.ServiceName, unknown.ServiceName);

        var fetchedFailed = await _client.GetFromJsonAsync<PaymentResponse>($"/payments/{failed.Reference}");
        Assert.NotNull(fetchedFailed);
        Assert.Equal(failed.FailureReason, fetchedFailed.FailureReason);
        Assert.Equal(failed.BillerName, fetchedFailed.BillerName);
        Assert.Equal(failed.ServiceName, fetchedFailed.ServiceName);

        var list = await _client.GetFromJsonAsync<List<PaymentResponse>>("/payments");
        Assert.NotNull(list);
        var listedUnknown = Assert.Single(list, p => p.Reference == unknown.Reference);
        Assert.Equal(unknown.FailureReason, listedUnknown.FailureReason);
        Assert.Equal(unknown.BillerName, listedUnknown.BillerName);
        Assert.Equal(unknown.ServiceName, listedUnknown.ServiceName);
    }

    [Fact]
    public async Task Unknown_Reference_Returns_Not_Found()
    {
        using var response = await _client.GetAsync("/payments/does-not-exist");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
