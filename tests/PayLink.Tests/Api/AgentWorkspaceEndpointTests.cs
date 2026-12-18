using System.Net;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Serialization;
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
using PayLink.Modules.Accounts.Application.Accounts;
using PayLink.Modules.Accounts.Infrastructure.Persistence;
using PayLink.Modules.Audit.Infrastructure.Persistence;
using PayLink.Modules.BillerCatalog.Infrastructure.Persistence;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;
using PayLink.Modules.FeesAndCommissions.Application.Contracts;
using PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;
using PayLink.Modules.Notifications.Infrastructure.Persistence;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.Tests.Api;

public sealed class AgentWorkspaceEndpointTests : IClassFixture<AgentWorkspaceApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly AgentWorkspaceApiFactory _factory;

    public AgentWorkspaceEndpointTests(AgentWorkspaceApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task LookupCustomer_Requires_Agent_Role()
        => await AssertRequiresAgentRoleAsync("/agents/customers/lookup?query=alice@example.com");

    [Fact]
    public async Task LookupCustomer_Finds_Customer_By_Email_Or_Id_And_Excludes_NonCustomers()
    {
        await _factory.ResetDatabasesAsync();
        var customer = await _factory.CreateCustomerAsync("alice@paylink.eg", "+201001112233", "Alice Customer", "Pass123!");
        var agent = await _factory.CreateAgentAsync("agent@paylink.eg", "+201009998877", "Agent One", "Pass123!", "TERM-01");

        using var agentClient = _factory.CreateRoleClient("Agent", agent.UserId);

        using var emptyResponse = await agentClient.GetAsync("/agents/customers/lookup?query=%20");
        Assert.Equal(HttpStatusCode.BadRequest, emptyResponse.StatusCode);

        using var byEmailResponse = await agentClient.GetAsync("/agents/customers/lookup?query=ALICE%40PAYLINK.EG");
        Assert.Equal(HttpStatusCode.OK, byEmailResponse.StatusCode);
        var byEmail = await byEmailResponse.Content.ReadFromJsonAsync<AccountSummaryDto>(JsonOptions);
        Assert.NotNull(byEmail);
        Assert.Equal(customer.UserId, byEmail.UserId);
        Assert.Equal("alice@paylink.eg", byEmail.Email);
        Assert.Equal("Alice Customer", byEmail.FullName);
        Assert.Equal("Customer", byEmail.AccountType);

        using var byIdResponse = await agentClient.GetAsync($"/agents/customers/lookup?query={Uri.EscapeDataString(customer.UserId)}");
        Assert.Equal(HttpStatusCode.OK, byIdResponse.StatusCode);
        var byId = await byIdResponse.Content.ReadFromJsonAsync<AccountSummaryDto>(JsonOptions);
        Assert.NotNull(byId);
        Assert.Equal(customer.UserId, byId.UserId);

        using var nonCustomerResponse = await agentClient.GetAsync("/agents/customers/lookup?query=agent@paylink.eg");
        Assert.Equal(HttpStatusCode.NotFound, nonCustomerResponse.StatusCode);

        using var missingResponse = await agentClient.GetAsync("/agents/customers/lookup?query=missing@paylink.eg");
        Assert.Equal(HttpStatusCode.NotFound, missingResponse.StatusCode);
    }

    [Fact]
    public async Task LookupCustomer_Includes_WalletBalance_And_BlockStatus()
    {
        await _factory.ResetDatabasesAsync();
        var customer = await _factory.CreateCustomerAsync("alice@paylink.eg", "+201001112233", "Alice Customer", "Pass123!");
        var agent = await _factory.CreateAgentAsync("agent@paylink.eg", "+201009998877", "Agent One", "Pass123!", "TERM-01");

        using var agentClient = _factory.CreateRoleClient("Agent", agent.UserId);
        using var adminClient = _factory.CreateRoleClient("Admin", "admin-1");

        using var topUpResponse = await agentClient.PostAsJsonAsync("/agents/wallet-top-ups", new
        {
            customerId = customer.UserId,
            amount = 250m
        });
        Assert.Equal(HttpStatusCode.OK, topUpResponse.StatusCode);

        using var blockResponse = await adminClient.PostAsync($"/admin/accounts/customers/{Uri.EscapeDataString(customer.UserId)}/block", null);
        Assert.Equal(HttpStatusCode.NoContent, blockResponse.StatusCode);

        using var blockedLookupResponse = await agentClient.GetAsync("/agents/customers/lookup?query=alice@paylink.eg");
        Assert.Equal(HttpStatusCode.OK, blockedLookupResponse.StatusCode);
        var blockedLookup = await blockedLookupResponse.Content.ReadFromJsonAsync<AgentCustomerLookupDto>(JsonOptions);
        Assert.NotNull(blockedLookup);
        Assert.Equal(customer.UserId, blockedLookup.UserId);
        Assert.Equal(250m, blockedLookup.AvailableBalance);
        Assert.Equal(0m, blockedLookup.HeldBalance);
        Assert.Equal("EGP", blockedLookup.Currency);
        Assert.True(blockedLookup.IsBlocked);
        Assert.Null(blockedLookup.BlockedUntilUtc);

        using var unblockResponse = await adminClient.PostAsync($"/admin/accounts/customers/{Uri.EscapeDataString(customer.UserId)}/unblock", null);
        Assert.Equal(HttpStatusCode.NoContent, unblockResponse.StatusCode);

        using var unblockedLookupResponse = await agentClient.GetAsync("/agents/customers/lookup?query=alice@paylink.eg");
        Assert.Equal(HttpStatusCode.OK, unblockedLookupResponse.StatusCode);
        var unblockedLookup = await unblockedLookupResponse.Content.ReadFromJsonAsync<AgentCustomerLookupDto>(JsonOptions);
        Assert.NotNull(unblockedLookup);
        Assert.False(unblockedLookup.IsBlocked);
    }

    [Fact]
    public async Task GetAgentCommissions_Requires_Agent_Role()
        => await AssertRequiresAgentRoleAsync("/agents/commissions");

    private async Task AssertRequiresAgentRoleAsync(string path)
    {
        await _factory.ResetDatabasesAsync();

        using var anonClient = _factory.CreateClient();
        using var anonResponse = await anonClient.GetAsync(path);
        Assert.Equal(HttpStatusCode.Unauthorized, anonResponse.StatusCode);

        using var customerClient = _factory.CreateRoleClient("Customer", "cust-1");
        using var customerResponse = await customerClient.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, customerResponse.StatusCode);

        using var adminClient = _factory.CreateRoleClient("Admin", "admin-1");
        using var adminResponse = await adminClient.GetAsync(path);
        Assert.Equal(HttpStatusCode.Forbidden, adminResponse.StatusCode);
    }

    [Fact]
    public async Task GetAgentCommissions_Returns_Only_Authenticated_Agents_Commissions()
    {
        await _factory.ResetDatabasesAsync();
        var agent1 = await _factory.CreateAgentAsync("agent1@paylink.eg", "+201001110001", "Agent One", "Pass123!", "TERM-01");
        var agent2 = await _factory.CreateAgentAsync("agent2@paylink.eg", "+201001110002", "Agent Two", "Pass123!", "TERM-02");

        await _factory.ProcessCommissionAsync(agent1.UserId, "PAY-A1-1", 10m, CommissionPaymentOutcome.Completed, promotionApplied: false);
        await _factory.ProcessCommissionAsync(agent2.UserId, "PAY-A2-1", 10m, CommissionPaymentOutcome.Completed, promotionApplied: false);

        using var agent1Client = _factory.CreateRoleClient("Agent", agent1.UserId);
        using var response = await agent1Client.GetAsync("/agents/commissions");
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);

        var commissions = await response.Content.ReadFromJsonAsync<List<AgentCommissionResult>>(JsonOptions);
        Assert.NotNull(commissions);
        var item = Assert.Single(commissions);
        Assert.Equal("PAY-A1-1", item.PaymentReference);
        Assert.Equal(agent1.UserId, item.AgentId);
        Assert.Equal(CommissionDecisionStatus.Credited, item.Status);
        Assert.True(item.Amount > 0m);
    }
}

public sealed class AgentWorkspaceApiFactory : WebApplicationFactory<Program>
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
            }).AddScheme<AuthenticationSchemeOptions, AgentWorkspaceTestAuthHandler>("Test", _ => { });

            services.RemoveAll<PayLink.Modules.Audit.Application.Auditing.IAuditLogger>();
            services.AddScoped<PayLink.Modules.Audit.Application.Auditing.IAuditLogger, AgentTestAuditLogger>();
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

    public async Task<AccountCreatedResult> CreateCustomerAsync(string email, string phone, string fullName, string password)
    {
        using var scope = Services.CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IAccountManagementService>();
        return await accounts.RegisterCustomerAsync(new RegisterCustomerRequest(email, phone, fullName, password));
    }

    public async Task<AccountCreatedResult> CreateAgentAsync(string email, string phone, string fullName, string password, string terminalCode)
    {
        using var scope = Services.CreateScope();
        var accounts = scope.ServiceProvider.GetRequiredService<IAccountManagementService>();
        return await accounts.CreateAgentAsync(new CreateAgentRequest(email, phone, fullName, password, terminalCode));
    }

    public async Task ProcessCommissionAsync(string agentId, string paymentReference, decimal serviceFee, CommissionPaymentOutcome outcome, bool promotionApplied)
    {
        using var scope = Services.CreateScope();
        var fees = scope.ServiceProvider.GetRequiredService<IFeesAndCommissionsService>();
        await fees.ProcessAgentCommissionAsync(new AgentCommissionRequest(agentId, paymentReference, serviceFee, outcome, promotionApplied));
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

public sealed class AgentWorkspaceTestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public AgentWorkspaceTestAuthHandler(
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

internal sealed class AgentTestAuditLogger(AuditDbContext auditDb) : PayLink.Modules.Audit.Application.Auditing.IAuditLogger
{
    private readonly PayLink.Modules.Audit.Infrastructure.Persistence.EfAuditLogger _inner = new(auditDb);

    public ValueTask LogAsync(PayLink.Modules.Audit.Application.Auditing.AuditEntry entry, CancellationToken cancellationToken = default)
        => _inner.LogAsync(entry, cancellationToken);

    public ValueTask LogInTransactionAsync(
        System.Data.Common.DbConnection connection,
        System.Data.Common.DbTransaction transaction,
        PayLink.Modules.Audit.Application.Auditing.AuditEntry entry,
        CancellationToken cancellationToken = default)
        => ValueTask.CompletedTask;
}
