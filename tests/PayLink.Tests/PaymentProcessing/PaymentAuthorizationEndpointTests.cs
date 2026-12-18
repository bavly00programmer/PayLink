using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Api.Endpoints;
using PayLink.Modules.BillerCatalog.Infrastructure.Persistence;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
using PayLink.Modules.Notifications.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.Tests.PaymentProcessing;

public sealed class PaymentAuthApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");
    private readonly SqliteConnection _feesConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _catalogConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _notificationsConnection = new("DataSource=:memory:");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _connection.Open();
        _feesConnection.Open();
        _catalogConnection.Open();
        _notificationsConnection.Open();

        builder.ConfigureServices(services =>
        {
            ReplaceDbContext<PaymentProcessingDbContext>(services, _connection);
            ReplaceDbContext<FeesAndCommissionsDbContext>(services, _feesConnection);
            ReplaceDbContext<BillerCatalogDbContext>(services, _catalogConnection);
            ReplaceDbContext<NotificationsDbContext>(services, _notificationsConnection);

            services.RemoveAll<IWalletGateway>();
            services.RemoveAll<ICustomerRiskProfileProvider>();
            services.AddScoped<IWalletGateway, SimulatedWalletGateway>();
            services.AddScoped<ICustomerRiskProfileProvider, SimulatedRiskProfileProvider>();

            services.AddAuthentication(options =>
                {
                    options.DefaultAuthenticateScheme = "Test";
                    options.DefaultChallengeScheme = "Test";
                })
                .AddScheme<AuthenticationSchemeOptions, PaymentAuthTestHandler>("Test", _ => { });
        });
    }

    public HttpClient CreateRoleClient(string role, string userId)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        client.DefaultRequestHeaders.Add("X-Test-UserId", userId);
        return client;
    }

    public void EnsureDatabase()
    {
        using var scope = Services.CreateScope();
        scope.ServiceProvider.GetRequiredService<PaymentProcessingDbContext>().Database.EnsureCreated();
        scope.ServiceProvider.GetRequiredService<FeesAndCommissionsDbContext>().Database.EnsureCreated();
        scope.ServiceProvider.GetRequiredService<NotificationsDbContext>().Database.EnsureCreated();
        var catalogDb = scope.ServiceProvider.GetRequiredService<BillerCatalogDbContext>();
        catalogDb.Database.EnsureCreated();
        BillerCatalogSeeder.SeedAsync(catalogDb).GetAwaiter().GetResult();
    }

    private static void ReplaceDbContext<TContext>(IServiceCollection services, SqliteConnection connection)
        where TContext : DbContext
    {
        var descriptors = services
            .Where(d => d.ServiceType == typeof(DbContextOptions<TContext>)
                        || d.ServiceType == typeof(IDbContextOptionsConfiguration<TContext>))
            .ToList();
        foreach (var d in descriptors) services.Remove(d);
        services.AddDbContext<TContext>(options => options.UseSqlite(connection));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _connection.Dispose();
            _feesConnection.Dispose();
            _catalogConnection.Dispose();
            _notificationsConnection.Dispose();
        }
    }
}

internal sealed class PaymentAuthTestHandler(
    IOptionsMonitor<AuthenticationSchemeOptions> options,
    ILoggerFactory logger,
    UrlEncoder encoder)
    : AuthenticationHandler<AuthenticationSchemeOptions>(options, logger, encoder)
{
    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Test-Role", out var roleValues))
            return Task.FromResult(AuthenticateResult.NoResult());

        var userId = Request.Headers.TryGetValue("X-Test-UserId", out var userValues)
            ? userValues.ToString()
            : "test-user";
        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim(ClaimTypes.Role, roleValues.ToString())
        };
        var identity = new ClaimsIdentity(claims, Scheme.Name);
        var principal = new ClaimsPrincipal(identity);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, Scheme.Name)));
    }
}

public sealed class PaymentAuthorizationEndpointTests : IClassFixture<PaymentAuthApiFactory>
{
    private readonly PaymentAuthApiFactory _factory;

    public PaymentAuthorizationEndpointTests(PaymentAuthApiFactory factory)
    {
        _factory = factory;
        factory.EnsureDatabase();
    }

    private static async Task<HttpResponseMessage> PostPaymentAsync(HttpClient client, string customerId, decimal amount = 100m)
    {
        var request = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(customerId, 1, amount))
        };
        request.Headers.Add("Idempotency-Key", Guid.NewGuid().ToString("N"));
        return await client.SendAsync(request);
    }

    [Fact]
    public async Task Unauthenticated_Post_And_Get_Payment_Return_Unauthorized()
    {
        using var anonClient = _factory.CreateClient();

        using var postResp = await PostPaymentAsync(anonClient, "cust-1");
        Assert.Equal(HttpStatusCode.Unauthorized, postResp.StatusCode);

        using var getResp = await anonClient.GetAsync("/payments/PAY-123");
        Assert.Equal(HttpStatusCode.Unauthorized, getResp.StatusCode);
    }

    [Fact]
    public async Task Admin_Cannot_Initiate_Or_Read_Payment()
    {
        using var customerClient = _factory.CreateRoleClient("Customer", "cust-owner");
        using var createdResp = await PostPaymentAsync(customerClient, "cust-owner");
        Assert.Equal(HttpStatusCode.OK, createdResp.StatusCode);
        var created = await createdResp.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(created);

        using var adminClient = _factory.CreateRoleClient("Admin", "admin-1");
        using var adminPost = await PostPaymentAsync(adminClient, "cust-owner");
        Assert.Equal(HttpStatusCode.Forbidden, adminPost.StatusCode);

        using var adminGet = await adminClient.GetAsync($"/payments/{created.Reference}");
        Assert.Equal(HttpStatusCode.Forbidden, adminGet.StatusCode);
    }

    [Fact]
    public async Task Customer_Can_Only_Initiate_And_Read_Own_Payments()
    {
        using var customerA = _factory.CreateRoleClient("Customer", "cust-a");
        using var customerB = _factory.CreateRoleClient("Customer", "cust-b");

        using var crossPost = await PostPaymentAsync(customerA, "cust-b");
        Assert.Equal(HttpStatusCode.Forbidden, crossPost.StatusCode);

        using var ownPost = await PostPaymentAsync(customerA, "cust-a");
        Assert.Equal(HttpStatusCode.OK, ownPost.StatusCode);
        var created = await ownPost.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(created);

        using var ownGet = await customerA.GetAsync($"/payments/{created.Reference}");
        Assert.Equal(HttpStatusCode.OK, ownGet.StatusCode);

        using var crossGet = await customerB.GetAsync($"/payments/{created.Reference}");
        Assert.Equal(HttpStatusCode.Forbidden, crossGet.StatusCode);
    }

    [Fact]
    public async Task Agent_Can_Initiate_And_Read_Only_Payments_They_Submitted()
    {
        using var agent1 = _factory.CreateRoleClient("Agent", "agent-1");
        using var agent2 = _factory.CreateRoleClient("Agent", "agent-2");

        using var postResp = await PostPaymentAsync(agent1, "walkin-cust-1");
        Assert.Equal(HttpStatusCode.OK, postResp.StatusCode);
        var created = await postResp.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(created);

        using var ownGet = await agent1.GetAsync($"/payments/{created.Reference}");
        Assert.Equal(HttpStatusCode.OK, ownGet.StatusCode);

        using var otherAgentGet = await agent2.GetAsync($"/payments/{created.Reference}");
        Assert.Equal(HttpStatusCode.Forbidden, otherAgentGet.StatusCode);
    }

    [Fact]
    public async Task SupportEmployee_Can_Read_Any_Payment_And_Notifications_While_Unauthorized_Callers_Are_Forbidden()
    {
        using var customerA = _factory.CreateRoleClient("Customer", "cust-support-a");
        using var customerB = _factory.CreateRoleClient("Customer", "cust-support-b");
        using var agent2 = _factory.CreateRoleClient("Agent", "agent-support-2");
        using var support = _factory.CreateRoleClient("SupportEmployee", "support-1");

        using var postResp = await PostPaymentAsync(customerA, "cust-support-a");
        Assert.Equal(HttpStatusCode.OK, postResp.StatusCode);
        var created = await postResp.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(created);

        using var supportPaymentGet = await support.GetAsync($"/payments/{created.Reference}");
        Assert.Equal(HttpStatusCode.OK, supportPaymentGet.StatusCode);

        using var supportNotificationsGet = await support.GetAsync($"/payments/{created.Reference}/notifications");
        Assert.Equal(HttpStatusCode.OK, supportNotificationsGet.StatusCode);

        using var missingGet = await support.GetAsync("/payments/PAY-DOES-NOT-EXIST");
        Assert.Equal(HttpStatusCode.NotFound, missingGet.StatusCode);

        using var customerBNotifications = await customerB.GetAsync($"/payments/{created.Reference}/notifications");
        Assert.Equal(HttpStatusCode.Forbidden, customerBNotifications.StatusCode);

        using var agent2Notifications = await agent2.GetAsync($"/payments/{created.Reference}/notifications");
        Assert.Equal(HttpStatusCode.Forbidden, agent2Notifications.StatusCode);
    }
}
