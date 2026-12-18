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
using PayLink.Modules.Accounts.Application.Accounts;
using PayLink.Modules.Accounts.Application.Wallet;
using PayLink.Modules.Accounts.Domain.Enums;
using PayLink.Modules.Accounts.Infrastructure.Persistence;
using PayLink.Modules.Audit.Infrastructure.Persistence;
using PayLink.Modules.BillerCatalog.Infrastructure.Persistence;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
using PayLink.Modules.Notifications.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.Tests.Api;

public sealed class AccountBlockingAndVelocityTests : IClassFixture<AccountBlockingApiFactory>
{
    private readonly AccountBlockingApiFactory _factory;

    public AccountBlockingAndVelocityTests(AccountBlockingApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Support_can_block_and_unblock_customer_with_audit_and_login_payment_enforcement()
    {
        await _factory.ResetDatabasesAsync();
        using var supportClient = _factory.CreateRoleClient("SupportEmployee", "support-1");
        using var adminClient = _factory.CreateRoleClient("Admin", "admin-1");
        using var anonClient = _factory.CreateClient();

        using var regResp = await anonClient.PostAsJsonAsync(
            "/accounts/customers",
            new RegisterCustomerRequest("blocked@paylink.test", "+201000000101", "Blocked Customer", "Pass!1234"));
        Assert.Equal(HttpStatusCode.Created, regResp.StatusCode);
        var customer = await regResp.Content.ReadFromJsonAsync<AccountCreatedResult>();
        Assert.NotNull(customer);

        await _factory.TopUpWalletAsync(customer.UserId, 500m);

        using var blockResp = await supportClient.PostAsync(
            $"/admin/accounts/customers/{customer.UserId}/block",
            content: null);
        Assert.Equal(HttpStatusCode.NoContent, blockResp.StatusCode);

        var auditAfterBlock = await _factory.GetAuditEntriesAsync();
        Assert.Contains(auditAfterBlock, e =>
            e.ActorId == "support-1"
            && e.Action == "CustomerBlocked"
            && e.EntityType == "Customer"
            && e.EntityId == customer.UserId);

        using var blockedLoginResp = await anonClient.PostAsJsonAsync(
            "/accounts/login",
            new AccountLoginRequest("blocked@paylink.test", "Pass!1234"));
        Assert.Equal(HttpStatusCode.Forbidden, blockedLoginResp.StatusCode);

        using var customerClient = _factory.CreateRoleClient("Customer", customer.UserId);
        var blockedPayReq = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(customer.UserId, 1, 100m))
        };
        blockedPayReq.Headers.Add("Idempotency-Key", "block-pay-1");
        using var blockedPayResp = await customerClient.SendAsync(blockedPayReq);
        Assert.Equal(HttpStatusCode.OK, blockedPayResp.StatusCode);
        var blockedPay = await blockedPayResp.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(blockedPay);
        Assert.Equal("Rejected", blockedPay.Status);

        using var unblockResp = await adminClient.PostAsync(
            $"/admin/accounts/customers/{customer.UserId}/unblock",
            content: null);
        Assert.Equal(HttpStatusCode.NoContent, unblockResp.StatusCode);

        var auditAfterUnblock = await _factory.GetAuditEntriesAsync();
        Assert.Contains(auditAfterUnblock, e =>
            e.ActorId == "admin-1"
            && e.Action == "CustomerUnblocked"
            && e.EntityType == "Customer"
            && e.EntityId == customer.UserId);

        using var unblockedLoginResp = await anonClient.PostAsJsonAsync(
            "/accounts/login",
            new AccountLoginRequest("blocked@paylink.test", "Pass!1234"));
        Assert.Equal(HttpStatusCode.OK, unblockedLoginResp.StatusCode);

        var unblockedPayReq = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(customer.UserId, 1, 100m))
        };
        unblockedPayReq.Headers.Add("Idempotency-Key", "unblock-pay-1");
        using var unblockedPayResp = await customerClient.SendAsync(unblockedPayReq);
        Assert.Equal(HttpStatusCode.OK, unblockedPayResp.StatusCode);
        var unblockedPay = await unblockedPayResp.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(unblockedPay);
        Assert.Equal("Completed", unblockedPay.Status);
    }

    [Fact]
    public async Task Exceeding_velocity_limit_locks_account_for_10_minutes_and_unlocks_after_window()
    {
        await _factory.ResetDatabasesAsync();
        using var client = _factory.CreateClient();

        using var regResp = await client.PostAsJsonAsync(
            "/accounts/customers",
            new RegisterCustomerRequest("velocity@paylink.test", "+201000000102", "Velocity Customer", "Pass!1234"));
        Assert.Equal(HttpStatusCode.Created, regResp.StatusCode);
        var customer = await regResp.Content.ReadFromJsonAsync<AccountCreatedResult>();
        Assert.NotNull(customer);

        await _factory.TopUpWalletAsync(customer.UserId, 2000m);
        using var customerClient = _factory.CreateRoleClient("Customer", customer.UserId);

        for (var i = 1; i <= 5; i++)
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "/payments")
            {
                Content = JsonContent.Create(new InitiatePaymentRequest(customer.UserId, 1, 20m))
            };
            req.Headers.Add("Idempotency-Key", $"vel-{i}");
            using var resp = await customerClient.SendAsync(req);
            Assert.Equal(HttpStatusCode.OK, resp.StatusCode);
            var pay = await resp.Content.ReadFromJsonAsync<PaymentResponse>();
            Assert.NotNull(pay);
            Assert.Equal("Completed", pay.Status);
        }

        // 6th payment in 60s triggers velocity rule and 10-minute lock.
        var sixthReq = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(customer.UserId, 1, 20m))
        };
        sixthReq.Headers.Add("Idempotency-Key", "vel-6");
        using var sixthResp = await customerClient.SendAsync(sixthReq);
        Assert.Equal(HttpStatusCode.OK, sixthResp.StatusCode);
        var sixthPay = await sixthResp.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(sixthPay);
        Assert.Equal("Rejected", sixthPay.Status);

        // Advance 2 minutes: past the 60s velocity window, still inside the 10-minute lock.
        _factory.Clock.Advance(TimeSpan.FromMinutes(2));

        using var lockedLoginResp = await client.PostAsJsonAsync(
            "/accounts/login",
            new AccountLoginRequest("velocity@paylink.test", "Pass!1234"));
        Assert.Equal(HttpStatusCode.Forbidden, lockedLoginResp.StatusCode);

        var seventhReq = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(customer.UserId, 1, 20m))
        };
        seventhReq.Headers.Add("Idempotency-Key", "vel-7");
        using var seventhResp = await customerClient.SendAsync(seventhReq);
        Assert.Equal(HttpStatusCode.OK, seventhResp.StatusCode);
        var seventhPay = await seventhResp.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(seventhPay);
        Assert.Equal("Rejected", seventhPay.Status);

        // Advance 9 more minutes (total 11 minutes > 10-minute lock): access is restored.
        _factory.Clock.Advance(TimeSpan.FromMinutes(9));

        using var unlockedLoginResp = await client.PostAsJsonAsync(
            "/accounts/login",
            new AccountLoginRequest("velocity@paylink.test", "Pass!1234"));
        Assert.Equal(HttpStatusCode.OK, unlockedLoginResp.StatusCode);

        var eighthReq = new HttpRequestMessage(HttpMethod.Post, "/payments")
        {
            Content = JsonContent.Create(new InitiatePaymentRequest(customer.UserId, 1, 20m))
        };
        eighthReq.Headers.Add("Idempotency-Key", "vel-8");
        using var eighthResp = await customerClient.SendAsync(eighthReq);
        Assert.Equal(HttpStatusCode.OK, eighthResp.StatusCode);
        var eighthPay = await eighthResp.Content.ReadFromJsonAsync<PaymentResponse>();
        Assert.NotNull(eighthPay);
        Assert.Equal("Completed", eighthPay.Status);
    }
}

public sealed class AccountBlockingApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _accountsConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _auditConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _catalogConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _billerIntegrationConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _feesConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _notificationsConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _paymentsConnection = new("DataSource=:memory:");

    public MutableTestTimeProvider Clock { get; } = new(new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero));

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

            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(Clock);

            services.RemoveAll<PayLink.Modules.Audit.Application.Auditing.IAuditLogger>();
            services.AddScoped<PayLink.Modules.Audit.Application.Auditing.IAuditLogger, SqliteSafeAuditLogger>();

            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = "Test";
                options.DefaultChallengeScheme = "Test";
            }).AddScheme<AuthenticationSchemeOptions, AccountBlockingTestAuthHandler>("Test", _ => { });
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
        Clock.SetUtcNow(new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero));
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

        var catalogDb = scope.ServiceProvider.GetRequiredService<BillerCatalogDbContext>();
        await BillerCatalogSeeder.SeedAsync(catalogDb);
    }

    public async Task TopUpWalletAsync(string userId, decimal amount)
    {
        using var scope = Services.CreateScope();
        var accountsDb = scope.ServiceProvider.GetRequiredService<AccountsDbContext>();
        var wallets = new PayLink.Modules.Accounts.Infrastructure.Services.WalletService(accountsDb, Clock);
        await wallets.TopUpAsync(userId, amount, TopUpMethod.SimulatedCard);
    }

    public async Task<IReadOnlyList<AuditRecord>> GetAuditEntriesAsync()
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        return await db.AuditEntries.AsNoTracking().ToListAsync();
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

public sealed class MutableTestTimeProvider(DateTimeOffset initialUtcNow) : TimeProvider
{
    private DateTimeOffset _utcNow = initialUtcNow;
    public override DateTimeOffset GetUtcNow() => _utcNow;
    public void SetUtcNow(DateTimeOffset value) => _utcNow = value;
    public void Advance(TimeSpan delta) => _utcNow = _utcNow.Add(delta);
}

internal sealed class SqliteSafeAuditLogger(AuditDbContext auditDb) : PayLink.Modules.Audit.Application.Auditing.IAuditLogger
{
    private readonly EfAuditLogger _inner = new(auditDb);

    public ValueTask LogAsync(PayLink.Modules.Audit.Application.Auditing.AuditEntry entry, CancellationToken cancellationToken = default)
        => _inner.LogAsync(entry, cancellationToken);

    public ValueTask LogInTransactionAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        PayLink.Modules.Audit.Application.Auditing.AuditEntry entry,
        CancellationToken cancellationToken = default)
        => ValueTask.CompletedTask;
}

internal sealed class AccountBlockingTestAuthHandler(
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
            : "admin";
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
