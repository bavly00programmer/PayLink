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
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Api.Endpoints;
using PayLink.Modules.Accounts.Application.Accounts;
using PayLink.Modules.Accounts.Domain.Enums;
using PayLink.Modules.Accounts.Infrastructure.Persistence;
using PayLink.Modules.Audit.Infrastructure.Persistence;
using PayLink.Modules.FeesAndCommissions.Application.Contracts;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;
using PayLink.Modules.Reconciliation.Application.Reconciliation;
using PayLink.Modules.Reconciliation.Infrastructure.Persistence;

namespace PayLink.Tests.Api;

public sealed class AdminAuditEndpointTests : IClassFixture<AdminAuditApiFactory>
{
    private readonly AdminAuditApiFactory _factory;

    public AdminAuditEndpointTests(AdminAuditApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Promotion_admin_actions_emit_FR25_audit_records()
    {
        await _factory.ResetDatabasesAsync();
        using var client = _factory.CreateAdminClient("admin-promo-1");

        var now = DateTimeOffset.UtcNow;
        using var createResponse = await client.PostAsJsonAsync(
            "/admin/fees/promotions",
            new PromotionRequest(1, "Winter Waiver", now.AddHours(-1), now.AddDays(1)));
        Assert.Equal(HttpStatusCode.Created, createResponse.StatusCode);
        var created = await createResponse.Content.ReadFromJsonAsync<PromotionView>();
        Assert.NotNull(created);

        using var deleteResponse = await client.DeleteAsync($"/admin/fees/promotions/{created.Id}");
        Assert.Equal(HttpStatusCode.NoContent, deleteResponse.StatusCode);

        var entries = await _factory.GetAuditEntriesAsync();
        Assert.Contains(entries, e =>
            e.ActorId == "admin-promo-1"
            && e.Action == "PromotionCreated"
            && e.EntityType == "Promotion"
            && e.EntityId == created.Id.ToString());
        Assert.Contains(entries, e =>
            e.ActorId == "admin-promo-1"
            && e.Action == "PromotionDisabled"
            && e.EntityType == "Promotion"
            && e.EntityId == created.Id.ToString());
    }

    [Fact]
    public async Task Account_and_agent_admin_actions_emit_FR25_audit_records()
    {
        await _factory.ResetDatabasesAsync();
        using var client = _factory.CreateAdminClient("admin-acct-1");

        using var registerCustomer = await client.PostAsJsonAsync(
            "/accounts/customers",
            new RegisterCustomerRequest("cust-audit@paylink.test", "+201000000001", "Audit Customer", "Pass!1234"));
        Assert.Equal(HttpStatusCode.Created, registerCustomer.StatusCode);
        var customer = await registerCustomer.Content.ReadFromJsonAsync<AccountCreatedResult>();
        Assert.NotNull(customer);

        using var createAgent = await client.PostAsJsonAsync(
            "/admin/accounts/agents",
            new CreateAgentRequest("agent-audit@paylink.test", "+201000000002", "Audit Agent", "Pass!1234", "TERM-99"));
        Assert.Equal(HttpStatusCode.Created, createAgent.StatusCode);
        var agent = await createAgent.Content.ReadFromJsonAsync<AccountCreatedResult>();
        Assert.NotNull(agent);

        using var upgradeCustomer = await client.PatchAsJsonAsync(
            $"/admin/accounts/customers/{customer.UserId}/verification",
            new UpgradeVerificationRequest(VerificationLevel.Verified));
        Assert.Equal(HttpStatusCode.NoContent, upgradeCustomer.StatusCode);

        var entries = await _factory.GetAuditEntriesAsync();
        Assert.Contains(entries, e =>
            e.ActorId == "admin-acct-1"
            && e.Action == "AgentCreated"
            && e.EntityType == "Agent"
            && e.EntityId == agent.UserId);
        Assert.Contains(entries, e =>
            e.ActorId == "admin-acct-1"
            && e.Action == "CustomerVerificationUpdated"
            && e.EntityType == "Customer"
            && e.EntityId == customer.UserId);
    }

    [Fact]
    public async Task Support_employee_admin_creation_emits_FR25_audit_record()
    {
        await _factory.ResetDatabasesAsync();
        using var client = _factory.CreateAdminClient("admin-support-1");

        using var createSupport = await client.PostAsJsonAsync(
            "/admin/accounts/support-employees",
            new
            {
                Email = "support-audit@paylink.test",
                PhoneNumber = "+201000000003",
                FullName = "Audit Support",
                Password = "Pass!1234"
            });
        Assert.Equal(HttpStatusCode.Created, createSupport.StatusCode);
        var support = await createSupport.Content.ReadFromJsonAsync<AccountCreatedResult>();
        Assert.NotNull(support);
        Assert.Equal("SupportEmployee", support.AccountType);

        var entries = await _factory.GetAuditEntriesAsync();
        Assert.Contains(entries, e =>
            e.ActorId == "admin-support-1"
            && e.Action == "SupportEmployeeCreated"
            && e.EntityType == "SupportEmployee"
            && e.EntityId == support.UserId);
    }

    [Fact]
    public async Task Reconciliation_admin_action_emits_FR25_audit_record()
    {
        await _factory.ResetDatabasesAsync();
        using var client = _factory.CreateAdminClient("admin-recon-1");

        using var response = await client.PostAsJsonAsync(
            "/admin/reconciliation/reports",
            new ReconcileSettlementRequest(
                1,
                new DateOnly(2026, 12, 18),
                "electro-2026-12-18.csv",
                "ExternalPaymentReference,Amount\nPAY-UNKNOWN-1,100.00"));
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var report = await response.Content.ReadFromJsonAsync<SettlementReportDto>();
        Assert.NotNull(report);

        var entries = await _factory.GetAuditEntriesAsync();
        Assert.Contains(entries, e =>
            e.ActorId == "admin-recon-1"
            && e.Action == "SettlementReconciled"
            && e.EntityType == "SettlementReport"
            && e.EntityId == report.Id.ToString());
    }
}

public sealed class AdminAuditApiFactory : WebApplicationFactory<Program>
{
    private readonly SqliteConnection _accountsConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _auditConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _feesConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _paymentsConnection = new("DataSource=:memory:");
    private readonly SqliteConnection _reconciliationConnection = new("DataSource=:memory:");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        _accountsConnection.Open();
        _auditConnection.Open();
        _feesConnection.Open();
        _paymentsConnection.Open();
        _reconciliationConnection.Open();

        builder.ConfigureServices(services =>
        {
            ReplaceDbContext<AccountsDbContext>(services, _accountsConnection);
            ReplaceDbContext<AuditDbContext>(services, _auditConnection);
            ReplaceDbContext<FeesAndCommissionsDbContext>(services, _feesConnection);
            ReplaceDbContext<PaymentProcessingDbContext>(services, _paymentsConnection);
            ReplaceDbContext<ReconciliationDbContext>(services, _reconciliationConnection);

            services.AddAuthentication(options =>
            {
                options.DefaultAuthenticateScheme = "Test";
                options.DefaultChallengeScheme = "Test";
            }).AddScheme<AuthenticationSchemeOptions, AdminAuditTestAuthHandler>("Test", _ => { });
        });
    }

    public HttpClient CreateAdminClient(string adminUserId)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", "Admin");
        client.DefaultRequestHeaders.Add("X-Test-UserId", adminUserId);
        return client;
    }

    public async Task ResetDatabasesAsync()
    {
        using var scope = Services.CreateScope();
        DbContext[] contexts =
        [
            scope.ServiceProvider.GetRequiredService<AccountsDbContext>(),
            scope.ServiceProvider.GetRequiredService<AuditDbContext>(),
            scope.ServiceProvider.GetRequiredService<FeesAndCommissionsDbContext>(),
            scope.ServiceProvider.GetRequiredService<PaymentProcessingDbContext>(),
            scope.ServiceProvider.GetRequiredService<ReconciliationDbContext>()
        ];
        foreach (var db in contexts)
        {
            await db.Database.EnsureDeletedAsync();
            await db.Database.EnsureCreatedAsync();
        }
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
            _feesConnection.Dispose();
            _paymentsConnection.Dispose();
            _reconciliationConnection.Dispose();
        }
    }
}

internal sealed class AdminAuditTestAuthHandler(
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
