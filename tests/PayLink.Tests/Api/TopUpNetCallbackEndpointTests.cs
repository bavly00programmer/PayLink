using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using PayLink.Api.Endpoints;
using PayLink.Api.Integrations;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Infrastructure.Persistence;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Domain.Callbacks;
using PayLink.Modules.BillerIntegration.Infrastructure.Adapters.TopUpNet;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.Tests.Api;

public sealed class LiveTopUpNetApiFactory : WebApplicationFactory<Program>
{
    public const string CallbackSecret = "test-topupnet-callback-secret";

    private readonly SqliteConnection _paymentsConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _catalogConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _billerIntegrationConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _feesConnection = new("DataSource=:memory:");

    public SpyWalletGateway WalletGateway { get; } = new();
    public bool ThrowOnNextResolution { get; set; }

    public Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> Handler { get; set; } =
        (_, _) => Task.FromResult(new HttpResponseMessage(HttpStatusCode.Accepted)
        {
            Content = JsonContent.Create(new { status = "Accepted", transactionId = "TOP-LIVE-1" })
        });

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _paymentsConnection.Open();
        _catalogConnection.Open();
        _billerIntegrationConnection.Open();
        _feesConnection.Open();

        builder.UseSetting("BillerIntegration:UseLiveAdapters", "true");
        builder.UseSetting("BillerIntegration:TopUpNet:BaseUrl", "http://mock-topupnet:8080");
        builder.UseSetting("BillerIntegration:TopUpNet:Timeout", "00:00:02");
        builder.UseSetting("BillerIntegration:TopUpNet:CallbackSecret", CallbackSecret);

        builder.ConfigureServices(services =>
        {
            ReplaceDbContext<PaymentProcessingDbContext>(services, _paymentsConnection);
            ReplaceDbContext<BillerCatalogDbContext>(services, _catalogConnection);
            ReplaceDbContext<BillerIntegrationDbContext>(services, _billerIntegrationConnection);
            ReplaceDbContext<FeesAndCommissionsDbContext>(services, _feesConnection);

            services.RemoveAll<IWalletGateway>();
            services.RemoveAll<ICustomerRiskProfileProvider>();
            services.AddSingleton<IWalletGateway>(WalletGateway);
            services.AddScoped<ICustomerRiskProfileProvider, SimulatedRiskProfileProvider>();

            services.RemoveAll<IPaymentResolutionGateway>();
            services.AddScoped<PaymentResolutionGateway>();
            services.AddScoped<IPaymentResolutionGateway>(sp =>
                new FaultInjectingResolutionGateway(sp.GetRequiredService<PaymentResolutionGateway>(), this));

            services.AddHttpClient<TopUpNetAdapter>()
                .ConfigurePrimaryHttpMessageHandler(() => new DelegatingStubHandler(this));

            services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "Test";
                    options.DefaultChallengeScheme = "Test";
                })
                .AddScheme<AuthenticationSchemeOptions, PayLink.Tests.PaymentProcessing.PaymentAuthTestHandler>("Test", _ => { });
        });
    }

    protected override void ConfigureClient(HttpClient client)
    {
        base.ConfigureClient(client);
        client.DefaultRequestHeaders.Add("X-Test-Role", "Agent");
        client.DefaultRequestHeaders.Add("X-Test-UserId", "test-agent");
    }

    public async Task<int> EnsureSeededAsync()
    {
        using var scope = Services.CreateScope();
        await scope.ServiceProvider.GetRequiredService<PaymentProcessingDbContext>().Database.EnsureCreatedAsync();
        await scope.ServiceProvider.GetRequiredService<BillerIntegrationDbContext>().Database.EnsureCreatedAsync();
        await scope.ServiceProvider.GetRequiredService<FeesAndCommissionsDbContext>().Database.EnsureCreatedAsync();

        var catalogDb = scope.ServiceProvider.GetRequiredService<BillerCatalogDbContext>();
        await catalogDb.Database.EnsureCreatedAsync();
        await BillerCatalogSeeder.SeedAsync(catalogDb);

        var reader = scope.ServiceProvider.GetRequiredService<IBillerCatalogReader>();
        var topUp = await reader.GetServiceByCodeAsync("TOPUP_MOBILE");
        return topUp!.ServiceId;
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _paymentsConnection.Dispose();
            _catalogConnection.Dispose();
            _billerIntegrationConnection.Dispose();
            _feesConnection.Dispose();
        }
    }

    private static void ReplaceDbContext<TContext>(IServiceCollection services, SqliteConnection connection)
        where TContext : DbContext
    {
        var toRemove = services
            .Where(d => d.ServiceType == typeof(DbContextOptions<TContext>)
                        || d.ServiceType == typeof(IDbContextOptionsConfiguration<TContext>))
            .ToList();
        foreach (var descriptor in toRemove) services.Remove(descriptor);

        services.AddDbContext<TContext>(options => options.UseSqlite(connection));
    }

    private sealed class FaultInjectingResolutionGateway(
        IPaymentResolutionGateway inner,
        LiveTopUpNetApiFactory owner) : IPaymentResolutionGateway
    {
        public Task<bool> ResolveBillerOutcomeAsync(
            string paymentReference,
            PayLink.Modules.BillerIntegration.Application.Billers.BillerOutcome outcome,
            string? failureReason = null,
            CancellationToken cancellationToken = default)
        {
            if (owner.ThrowOnNextResolution)
            {
                owner.ThrowOnNextResolution = false;
                throw new InvalidOperationException("Transient resolution failure.");
            }

            return inner.ResolveBillerOutcomeAsync(paymentReference, outcome, failureReason, cancellationToken);
        }
    }

    private sealed class DelegatingStubHandler(LiveTopUpNetApiFactory owner) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => owner.Handler(request, cancellationToken);
    }

    public sealed class SpyWalletGateway : IWalletGateway
    {
        private readonly Lock _gate = new();
        public List<string> HeldReferences { get; } = [];
        public List<string> ReleasedReferences { get; } = [];
        public List<string> CapturedReferences { get; } = [];
        public bool ThrowOnNextCapture { get; set; }

        public void Reset()
        {
            lock (_gate)
            {
                HeldReferences.Clear();
                ReleasedReferences.Clear();
                CapturedReferences.Clear();
                ThrowOnNextCapture = false;
            }
        }

        public Task<bool> TryHoldAsync(string customerId, string paymentReference, decimal amount, CancellationToken cancellationToken = default)
        {
            lock (_gate) HeldReferences.Add(paymentReference);
            return Task.FromResult(true);
        }

        public Task ReleaseAsync(string paymentReference, CancellationToken cancellationToken = default)
        {
            lock (_gate) ReleasedReferences.Add(paymentReference);
            return Task.CompletedTask;
        }

        public Task CaptureAsync(string paymentReference, CancellationToken cancellationToken = default)
        {
            lock (_gate)
            {
                if (ThrowOnNextCapture)
                {
                    ThrowOnNextCapture = false;
                    throw new InvalidOperationException("Transient wallet capture failure.");
                }

                CapturedReferences.Add(paymentReference);
            }

            return Task.CompletedTask;
        }
        public Task CreditAgentCommissionAsync(string agentId, string paymentReference, decimal amount, CancellationToken cancellationToken = default)
            => Task.CompletedTask;
    }


}

public sealed class TopUpNetCallbackEndpointTests(LiveTopUpNetApiFactory factory)
    : IClassFixture<LiveTopUpNetApiFactory>
{
    private async Task<PaymentResponse> CreateSentToBillerPaymentAsync(HttpClient client, int serviceId, decimal amount = 50.00m)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new
            {
                customerId = $"cust-topup-{Guid.NewGuid():N}",
                billerServiceId = serviceId,
                billAmount = amount,
                customerInput = new Dictionary<string, string> { ["MobileNumber"] = "01012345678" }
            })
        };
        request.Headers.Add("Idempotency-Key", $"idem-{Guid.NewGuid():N}");

        using var response = await client.SendAsync(request);
        response.EnsureSuccessStatusCode();
        return (await response.Content.ReadFromJsonAsync<PaymentResponse>())!;
    }

    private static HttpRequestMessage CreateSignedCallbackRequest(string billerCode, string rawJson, string? signatureOverride = null)
    {
        var signature = signatureOverride ?? ComputeSignature(rawJson);
        var request = new HttpRequestMessage(HttpMethod.Post, $"/callbacks/{billerCode}")
        {
            Content = new StringContent(rawJson, Encoding.UTF8, "application/json")
        };
        if (signature is not null)
        {
            request.Headers.TryAddWithoutValidation("X-Biller-Signature", signature);
        }

        return request;
    }

    private static string ComputeSignature(string rawJson) =>
        Convert.ToHexStringLower(
            HMACSHA256.HashData(
                Encoding.UTF8.GetBytes(LiveTopUpNetApiFactory.CallbackSecret),
                Encoding.UTF8.GetBytes(rawJson)));

    [Fact]
    public async Task PostPayment_Enters_SentToBiller_With_Hold_Intact_And_Signed_Success_Callback_Completes_It()
    {
        var serviceId = await factory.EnsureSeededAsync();
        factory.WalletGateway.Reset();
        using var client = factory.CreateClient();

        var payment = await CreateSentToBillerPaymentAsync(client, serviceId);
        Assert.Equal("SentToBiller", payment.Status);
        Assert.Single(factory.WalletGateway.HeldReferences, payment.Reference);
        Assert.Empty(factory.WalletGateway.CapturedReferences);
        Assert.Empty(factory.WalletGateway.ReleasedReferences);

        var callbackJson = JsonSerializer.Serialize(new
        {
            externalEventId = $"evt-{Guid.NewGuid():N}",
            paymentReference = payment.Reference,
            status = "Success",
            transactionId = "TOP-SETTLED-1"
        });
        using var cbRequest = CreateSignedCallbackRequest("topupnet", callbackJson);
        using var cbResponse = await client.SendAsync(cbRequest);
        Assert.Equal(HttpStatusCode.OK, cbResponse.StatusCode);

        var updated = await client.GetFromJsonAsync<PaymentResponse>($"/payments/{payment.Reference}");
        Assert.Equal("Completed", updated!.Status);
        Assert.Single(factory.WalletGateway.CapturedReferences, payment.Reference);
        Assert.Empty(factory.WalletGateway.ReleasedReferences);
    }

    [Fact]
    public async Task Signed_Refused_Callback_Fails_Payment_And_Releases_Hold()
    {
        var serviceId = await factory.EnsureSeededAsync();
        factory.WalletGateway.Reset();
        using var client = factory.CreateClient();

        var payment = await CreateSentToBillerPaymentAsync(client, serviceId);
        Assert.Equal("SentToBiller", payment.Status);

        var callbackJson = JsonSerializer.Serialize(new
        {
            externalEventId = $"evt-{Guid.NewGuid():N}",
            paymentReference = payment.Reference,
            status = "Refused",
            reason = "Carrier rejected top-up."
        });
        using var cbRequest = CreateSignedCallbackRequest("topupnet", callbackJson);
        using var cbResponse = await client.SendAsync(cbRequest);
        Assert.Equal(HttpStatusCode.OK, cbResponse.StatusCode);

        var updated = await client.GetFromJsonAsync<PaymentResponse>($"/payments/{payment.Reference}");
        Assert.Equal("Failed", updated!.Status);
        Assert.Single(factory.WalletGateway.ReleasedReferences, payment.Reference);
        Assert.Empty(factory.WalletGateway.CapturedReferences);
    }

    [Fact]
    public async Task Callback_Rejects_Missing_Or_Invalid_Signature_With_401()
    {
        var serviceId = await factory.EnsureSeededAsync();
        factory.WalletGateway.Reset();
        using var client = factory.CreateClient();

        var payment = await CreateSentToBillerPaymentAsync(client, serviceId);
        var callbackJson = JsonSerializer.Serialize(new
        {
            externalEventId = $"evt-{Guid.NewGuid():N}",
            paymentReference = payment.Reference,
            status = "Success"
        });

        using var missingSigReq = new HttpRequestMessage(HttpMethod.Post, "/callbacks/topupnet")
        {
            Content = new StringContent(callbackJson, Encoding.UTF8, "application/json")
        };
        using var missingSigRes = await client.SendAsync(missingSigReq);
        Assert.Equal(HttpStatusCode.Unauthorized, missingSigRes.StatusCode);

        using var badSigReq = CreateSignedCallbackRequest("topupnet", callbackJson, "0000deadbeef");
        using var badSigRes = await client.SendAsync(badSigReq);
        Assert.Equal(HttpStatusCode.Unauthorized, badSigRes.StatusCode);

        var stillPending = await client.GetFromJsonAsync<PaymentResponse>($"/payments/{payment.Reference}");
        Assert.Equal("SentToBiller", stillPending!.Status);
    }

    [Fact]
    public async Task Duplicate_And_Processing_Callbacks_Are_Ignored_With_200_HardCase6()
    {
        var serviceId = await factory.EnsureSeededAsync();
        factory.WalletGateway.Reset();
        using var client = factory.CreateClient();

        var payment = await CreateSentToBillerPaymentAsync(client, serviceId);
        var eventId = $"evt-{Guid.NewGuid():N}";
        var callbackJson = JsonSerializer.Serialize(new
        {
            externalEventId = eventId,
            paymentReference = payment.Reference,
            status = "Success"
        });

        using (var firstReq = CreateSignedCallbackRequest("topupnet", callbackJson))
        using (var firstRes = await client.SendAsync(firstReq))
        {
            Assert.Equal(HttpStatusCode.OK, firstRes.StatusCode);
        }

        using (var dupReq = CreateSignedCallbackRequest("topupnet", callbackJson))
        using (var dupRes = await client.SendAsync(dupReq))
        {
            Assert.Equal(HttpStatusCode.OK, dupRes.StatusCode);
        }

        Assert.Single(factory.WalletGateway.CapturedReferences, payment.Reference);

        // Verify an actively Processing callback row is also ignored with 200 OK
        var processingEventId = $"evt-proc-{Guid.NewGuid():N}";
        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BillerIntegrationDbContext>();
            db.BillerCallbacks.Add(BillerCallback.CreateProcessing(
                "TOPUPNET",
                processingEventId,
                payment.Reference,
                "Success",
                null,
                "{}",
                DateTimeOffset.UtcNow));
            await db.SaveChangesAsync();
        }

        var procJson = JsonSerializer.Serialize(new
        {
            externalEventId = processingEventId,
            paymentReference = payment.Reference,
            status = "Success"
        });
        using var procReq = CreateSignedCallbackRequest("topupnet", procJson);
        using var procRes = await client.SendAsync(procReq);
        Assert.Equal(HttpStatusCode.OK, procRes.StatusCode);
        Assert.Single(factory.WalletGateway.CapturedReferences, payment.Reference);
    }

    [Fact]
    public async Task Transient_Failure_Marks_Callback_Failed_And_Allows_Retry_Recovery()
    {
        var serviceId = await factory.EnsureSeededAsync();
        factory.WalletGateway.Reset();
        using var client = factory.CreateClient();

        var payment = await CreateSentToBillerPaymentAsync(client, serviceId);
        var eventId = $"evt-retry-{Guid.NewGuid():N}";
        var callbackJson = JsonSerializer.Serialize(new
        {
            externalEventId = eventId,
            paymentReference = payment.Reference,
            status = "Success"
        });

        factory.ThrowOnNextResolution = true;
        using (var failReq = CreateSignedCallbackRequest("topupnet", callbackJson))
        using (var failRes = await client.SendAsync(failReq))
        {
            Assert.Equal(HttpStatusCode.InternalServerError, failRes.StatusCode);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BillerIntegrationDbContext>();
            var row = await db.BillerCallbacks.SingleAsync(x => x.ExternalEventId == eventId);
            Assert.Equal(BillerCallbackStatus.Failed, row.Status);
        }

        using (var retryReq = CreateSignedCallbackRequest("topupnet", callbackJson))
        using (var retryRes = await client.SendAsync(retryReq))
        {
            Assert.Equal(HttpStatusCode.OK, retryRes.StatusCode);
        }

        using (var scope = factory.Services.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<BillerIntegrationDbContext>();
            var row = await db.BillerCallbacks.SingleAsync(x => x.ExternalEventId == eventId);
            Assert.Equal(BillerCallbackStatus.Processed, row.Status);
        }

        var completed = await client.GetFromJsonAsync<PaymentResponse>($"/payments/{payment.Reference}");
        Assert.Equal("Completed", completed!.Status);
        Assert.Single(factory.WalletGateway.CapturedReferences, payment.Reference);
    }

    [Fact]
    public async Task Concurrent_Duplicate_Callbacks_Charge_Only_Once()
    {
        var serviceId = await factory.EnsureSeededAsync();
        factory.WalletGateway.Reset();
        using var client = factory.CreateClient();

        var payment = await CreateSentToBillerPaymentAsync(client, serviceId);
        var eventId = $"evt-conc-{Guid.NewGuid():N}";
        var callbackJson = JsonSerializer.Serialize(new
        {
            externalEventId = eventId,
            paymentReference = payment.Reference,
            status = "Success"
        });

        var tasks = Enumerable.Range(0, 6).Select(async _ =>
        {
            using var req = CreateSignedCallbackRequest("topupnet", callbackJson);
            using var res = await client.SendAsync(req);
            return res.StatusCode;
        });

        var statuses = await Task.WhenAll(tasks);
        Assert.All(statuses, s => Assert.Equal(HttpStatusCode.OK, s));
        Assert.Single(factory.WalletGateway.CapturedReferences, payment.Reference);
    }
}
