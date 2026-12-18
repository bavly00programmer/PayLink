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
using PayLink.Modules.Audit.Application.Auditing;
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

    [Fact]
    public async Task Get_audit_log_requires_admin_role()
    {
        await _factory.ResetDatabasesAsync();
        using var anonClient = _factory.CreateClient();
        using var anonResponse = await anonClient.GetAsync("/admin/audit");
        Assert.Equal(HttpStatusCode.Unauthorized, anonResponse.StatusCode);

        using var supportClient = _factory.CreateRoleClient("SupportEmployee", "sup-1");
        using var supportResponse = await supportClient.GetAsync("/admin/audit");
        Assert.Equal(HttpStatusCode.Forbidden, supportResponse.StatusCode);
    }

    [Fact]
    public async Task Get_audit_log_filters_by_actor_action_entity_date_range_and_paginates()
    {
        await _factory.ResetDatabasesAsync();
        await _factory.SeedAuditEntriesAsync(
            new AuditRecord
            {
                ActorId = "admin-1",
                Action = "BillerCreated",
                EntityType = "Biller",
                EntityId = "1",
                OccurredAt = new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero),
                Details = "older",
            },
            new AuditRecord
            {
                ActorId = "admin-1",
                Action = "PromotionCreated",
                EntityType = "Promotion",
                EntityId = "10",
                OccurredAt = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero),
                Details = "first",
            },
            new AuditRecord
            {
                ActorId = "admin-2",
                Action = "PromotionCreated",
                EntityType = "Promotion",
                EntityId = "11",
                OccurredAt = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero),
                Details = "other-actor",
            },
            new AuditRecord
            {
                ActorId = "admin-1",
                Action = "PromotionCreated",
                EntityType = "Promotion",
                EntityId = "12",
                OccurredAt = new DateTimeOffset(2026, 12, 18, 11, 0, 0, TimeSpan.Zero),
                Details = "second",
            },
            new AuditRecord
            {
                ActorId = "admin-1",
                Action = "PromotionDisabled",
                EntityType = "Promotion",
                EntityId = "12",
                OccurredAt = new DateTimeOffset(2026, 12, 19, 8, 0, 0, TimeSpan.Zero),
                Details = "after-range",
            });

        using var client = _factory.CreateAdminClient("admin-reader");

        using var filteredResponse = await client.GetAsync(
            "/admin/audit?actor=admin-1&action=PromotionCreated&entity=Promotion&from=2026-12-18&to=2026-12-18&page=1&pageSize=1");
        Assert.Equal(HttpStatusCode.OK, filteredResponse.StatusCode);

        var page1 = await filteredResponse.Content.ReadFromJsonAsync<AuditLogPage>();
        Assert.NotNull(page1);
        Assert.Equal(1, page1.Page);
        Assert.Equal(1, page1.PageSize);
        Assert.Equal(2, page1.TotalCount);
        var firstItem = Assert.Single(page1.Items);
        Assert.Equal("12", firstItem.EntityId);
        Assert.Equal("admin-1", firstItem.ActorId);

        using var page2Response = await client.GetAsync(
            "/admin/audit?actor=admin-1&action=PromotionCreated&entity=Promotion&from=2026-12-18&to=2026-12-18&page=2&pageSize=1");
        Assert.Equal(HttpStatusCode.OK, page2Response.StatusCode);

        var page2 = await page2Response.Content.ReadFromJsonAsync<AuditLogPage>();
        Assert.NotNull(page2);
        Assert.Equal(2, page2.Page);
        Assert.Equal(2, page2.TotalCount);
        var secondItem = Assert.Single(page2.Items);
        Assert.Equal("10", secondItem.EntityId);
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
        => CreateRoleClient("Admin", adminUserId);

    public HttpClient CreateRoleClient(string role, string userId)
    {
        var client = CreateClient();
        client.DefaultRequestHeaders.Add("X-Test-Role", role);
        client.DefaultRequestHeaders.Add("X-Test-UserId", userId);
        return client;
    }

    public async Task SeedAuditEntriesAsync(params AuditRecord[] records)
    {
        using var scope = Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<AuditDbContext>();
        db.AuditEntries.AddRange(records);
        await db.SaveChangesAsync();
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
