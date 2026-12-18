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
using PayLink.Modules.Accounts.Infrastructure.Persistence;
using PayLink.Modules.Audit.Infrastructure.Persistence;
using PayLink.Modules.BillerCatalog.Infrastructure.Persistence;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
using PayLink.Modules.Notifications.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Domain.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.Tests.Api;

public sealed class PaymentHistoryEndpointTests : IClassFixture<PaymentHistoryApiFactory>
{
    private readonly PaymentHistoryApiFactory _factory;

    public PaymentHistoryEndpointTests(PaymentHistoryApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task GetPayments_Requires_Customer_Or_Agent_Role()
    {
        await _factory.ResetDatabasesAsync();

        using var anonClient = _factory.CreateClient();
        using var anonResponse = await anonClient.GetAsync("/payments");
        Assert.Equal(HttpStatusCode.Unauthorized, anonResponse.StatusCode);

        using var adminClient = _factory.CreateRoleClient("Admin", "admin-1");
        using var adminResponse = await adminClient.GetAsync("/payments");
        Assert.Equal(HttpStatusCode.Forbidden, adminResponse.StatusCode);

        using var supportClient = _factory.CreateRoleClient("SupportEmployee", "support-1");
        using var supportResponse = await supportClient.GetAsync("/payments");
        Assert.Equal(HttpStatusCode.Forbidden, supportResponse.StatusCode);

        using var customerClient = _factory.CreateRoleClient("Customer", "cust-1");
        using var customerResponse = await customerClient.GetAsync("/payments");
        Assert.Equal(HttpStatusCode.OK, customerResponse.StatusCode);
        var customerPayments = await customerResponse.Content.ReadFromJsonAsync<List<PaymentResponse>>();
        Assert.NotNull(customerPayments);
        Assert.Empty(customerPayments);

        using var agentClient = _factory.CreateRoleClient("Agent", "agent-1");
        using var agentResponse = await agentClient.GetAsync("/payments");
        Assert.Equal(HttpStatusCode.OK, agentResponse.StatusCode);
        var agentPayments = await agentResponse.Content.ReadFromJsonAsync<List<PaymentResponse>>();
        Assert.NotNull(agentPayments);
        Assert.Empty(agentPayments);
    }

    [Fact]
    public async Task GetPayments_For_Customer_Returns_Only_Own_Payments_Most_Recent_First()
    {
        await _factory.ResetDatabasesAsync();
        var t1 = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);
        var t2 = new DateTimeOffset(2026, 12, 18, 11, 0, 0, TimeSpan.Zero);
        var t3 = new DateTimeOffset(2026, 12, 18, 12, 0, 0, TimeSpan.Zero);

        await _factory.SeedPaymentsAsync(
            CreateRecord("PAY-CUST1-OLD", "cust-1", null, PaymentStatus.Completed, t1),
            CreateRecord("PAY-CUST2-OTHER", "cust-2", null, PaymentStatus.Completed, t3),
            CreateRecord("PAY-CUST1-NEW", "cust-1", "agent-1", PaymentStatus.SentToBiller, t2));

        using var customerClient = _factory.CreateRoleClient("Customer", "cust-1");
        using var response = await customerClient.GetAsync("/payments");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payments = await response.Content.ReadFromJsonAsync<List<PaymentResponse>>();
        Assert.NotNull(payments);
        Assert.Equal(["PAY-CUST1-NEW", "PAY-CUST1-OLD"], payments.Select(p => p.Reference).ToArray());
    }

    [Fact]
    public async Task GetPayments_For_Agent_Returns_Only_Agent_Initiated_Payments_Most_Recent_First()
    {
        await _factory.ResetDatabasesAsync();
        var t1 = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);
        var t2 = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
        var t3 = new DateTimeOffset(2026, 12, 18, 11, 0, 0, TimeSpan.Zero);

        await _factory.SeedPaymentsAsync(
            CreateRecord("PAY-AGENT1-OLD", "cust-1", "agent-1", PaymentStatus.Completed, t1),
            CreateRecord("PAY-AGENT2-OTHER", "cust-1", "agent-2", PaymentStatus.Completed, t2),
            CreateRecord("PAY-CUST-DIRECT", "cust-1", null, PaymentStatus.Completed, t3),
            CreateRecord("PAY-AGENT1-NEW", "cust-2", "agent-1", PaymentStatus.Failed, t3));

        using var agentClient = _factory.CreateRoleClient("Agent", "agent-1");
        using var response = await agentClient.GetAsync("/payments");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payments = await response.Content.ReadFromJsonAsync<List<PaymentResponse>>();
        Assert.NotNull(payments);
        Assert.Equal(["PAY-AGENT1-NEW", "PAY-AGENT1-OLD"], payments.Select(p => p.Reference).ToArray());
    }

    [Fact]
    public async Task GetPayments_For_Agent_Includes_CustomerName_And_CustomerEmail()
    {
        await _factory.ResetDatabasesAsync();
        await _factory.SeedCustomersAsync(
            ("cust-1", "nadia@paylink.eg", "Nadia Hassan"),
            ("cust-2", "karim@paylink.eg", "Karim Adel"));

        var t1 = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);
        var t2 = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);
        await _factory.SeedPaymentsAsync(
            CreateRecord("PAY-A1", "cust-1", "agent-1", PaymentStatus.Completed, t1),
            CreateRecord("PAY-A2", "cust-2", "agent-1", PaymentStatus.Completed, t2));

        using var agentClient = _factory.CreateRoleClient("Agent", "agent-1");
        using var response = await agentClient.GetAsync("/payments");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var payments = await response.Content.ReadFromJsonAsync<List<PaymentResponse>>();
        Assert.NotNull(payments);
        Assert.Equal(2, payments.Count);
        Assert.Equal("Karim Adel", payments[0].CustomerName);
        Assert.Equal("karim@paylink.eg", payments[0].CustomerEmail);
        Assert.Equal("Nadia Hassan", payments[1].CustomerName);
        Assert.Equal("nadia@paylink.eg", payments[1].CustomerEmail);
    }

    private static PaymentRecord CreateRecord(
        string reference,
        string customerId,
        string? agentId,
        PaymentStatus status,
        DateTimeOffset createdAt)
    {
        return new PaymentRecord
        {
            Id = Guid.NewGuid(),
            Reference = reference,
            CustomerId = customerId,
            IdempotencyKey = $"idem-{reference}",
            BillerServiceId = 1,
            AgentId = agentId,
            BillAmount = 100m,
            FeeAmount = 5m,
            Status = status,
            CreatedAt = createdAt,
            History =
            [
                new PaymentHistoryRecord { Status = PaymentStatus.Initiated, OccurredAt = createdAt },
                new PaymentHistoryRecord { Status = status, OccurredAt = createdAt.AddSeconds(1) }
            ]
        };
    }
}

public sealed class PaymentHistoryApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _accountsConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _auditConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _catalogConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _billerIntegrationConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _feesConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _notificationsConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _paymentsConnection = new("DataSource=:memory:");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _accountsConnection.Open();
        _auditConnection.Open();
        _catalogConnection.Open();
        _billerIntegrationConnection.Open();
        _feesConnection.Open();
        _notificationsConnection.Open();
        _paymentsConnection.Open();

        builder.ConfigureServices(services =>
        {
            ReplaceDbContext<AccountsDbContext>(services, _accountsConnection);
            ReplaceDbContext<AuditDbContext>(services, _auditConnection);
            ReplaceDbContext<BillerCatalogDbContext>(services, _catalogConnection);
            ReplaceDbContext<BillerIntegrationDbContext>(services, _billerIntegrationConnection);
            ReplaceDbContext<FeesAndCommissionsDbContext>(services, _feesConnection);
            ReplaceDbContext<NotificationsDbContext>(services, _notificationsConnection);
            ReplaceDbContext<PaymentProcessingDbContext>(services, _paymentsConnection);

            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = "Test";
                options.DefaultChallengeScheme = "Test";
            }).AddScheme<AuthenticationSchemeOptions, PaymentHistoryTestAuthHandler>("Test", _ => { });
        });
    }

    public HttpClient CreateRoleClient(string role, string userId)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        client.DefaultRequestHeaders.Add("X-Test-UserId", userId);
        return client;
    }

    public async Task ResetDatabasesAsync()
    {
        using var scope = Services.CreateScope();
        DbContext[] contexts =
        [
            scope.ServiceProvider.GetRequiredService<AccountsDbContext>(),
            scope.ServiceProvider.GetRequiredService<AuditDbContext>(),
            scope.ServiceProvider.GetRequiredService<BillerCatalogDbContext>(),
            scope.ServiceProvider.GetRequiredService<BillerIntegrationDbContext>(),
            scope.ServiceProvider.GetRequiredService<FeesAndCommissionsDbContext>(),
            scope.ServiceProvider.GetRequiredService<NotificationsDbContext>(),
            scope.ServiceProvider.GetRequiredService<PaymentProcessingDbContext>()
        ];
        foreach (var db in contexts)
        {
            await db.Database.EnsureDeletedAsync();
            await db.Database.EnsureCreatedAsync();
        }
    }

    public async Task SeedPaymentsAsync(params PaymentRecord[] records)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<PaymentProcessingDbContext>();
        db.Payments.AddRange(records);
        await db.SaveChangesAsync();
    }

    public async Task SeedCustomersAsync(params (string UserId, string Email, string FullName)[] customers)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AccountsDbContext>();
        foreach (var (userId, email, fullName) in customers)
        {
            db.Users.Add(new ApplicationUser
            {
                Id = userId,
                UserName = email,
                NormalizedUserName = email.ToUpperInvariant(),
                Email = email,
                NormalizedEmail = email.ToUpperInvariant(),
                FullName = fullName
            });
        }
        await db.SaveChangesAsync();
    }

    private static void ReplaceDbContext<TContext>(IServiceCollection services, SqliteConnection connection)
        where TContext : DbContext
    {
        services.RemoveAll<DbContextOptions<TContext>>();
        services.RemoveAll<IDbContextOptionsConfiguration<TContext>>();
        services.AddDbContext<TContext>(options => options.UseSqlite(connection));
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            _accountsConnection.Dispose();
            _auditConnection.Dispose();
            _catalogConnection.Dispose();
            _billerIntegrationConnection.Dispose();
            _feesConnection.Dispose();
            _notificationsConnection.Dispose();
            _paymentsConnection.Dispose();
        }
    }
}

public sealed class PaymentHistoryTestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public PaymentHistoryTestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue("X-Test-Role", out var roleValues)
            || !Request.Headers.TryGetValue("X-Test-UserId", out var userIdValues))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var role = roleValues.ToString();
        var userId = userIdValues.ToString();
        if (string.IsNullOrWhiteSpace(role) || string.IsNullOrWhiteSpace(userId))
        {
            return Task.FromResult(AuthenticateResult.NoResult());
        }

        var identity = new ClaimsIdentity(
        [
            new Claim(ClaimTypes.NameIdentifier, userId),
            new Claim(ClaimTypes.Role, role)
        ], Scheme.Name);
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name)));
    }
}
