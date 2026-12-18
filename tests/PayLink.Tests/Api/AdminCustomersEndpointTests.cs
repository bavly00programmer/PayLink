using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using PayLink.Modules.Accounts.Application.Accounts;
using PayLink.Modules.Accounts.Domain.Enums;

namespace PayLink.Tests.Api;

public sealed class AdminCustomersEndpointTests : IClassFixture<AccountBlockingApiFactory>
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly AccountBlockingApiFactory _factory;

    public AdminCustomersEndpointTests(AccountBlockingApiFactory factory)
    {
        _factory = factory;
    }

    [Fact]
    public async Task Get_admin_customers_enforces_admin_and_support_authorization()
    {
        await _factory.ResetDatabasesAsync();
        using var anonClient = _factory.CreateClient();
        using var customerClient = _factory.CreateRoleClient("Customer", "cust-1");
        using var agentClient = _factory.CreateRoleClient("Agent", "agent-1");
        using var supportClient = _factory.CreateRoleClient("SupportEmployee", "support-1");
        using var adminClient = _factory.CreateRoleClient("Admin", "admin-1");

        using var anonResp = await anonClient.GetAsync("/admin/customers");
        Assert.Equal(HttpStatusCode.Unauthorized, anonResp.StatusCode);

        using var custResp = await customerClient.GetAsync("/admin/customers");
        Assert.Equal(HttpStatusCode.Forbidden, custResp.StatusCode);

        using var agentResp = await agentClient.GetAsync("/admin/customers");
        Assert.Equal(HttpStatusCode.Forbidden, agentResp.StatusCode);

        using var supportResp = await supportClient.GetAsync("/admin/customers");
        Assert.Equal(HttpStatusCode.OK, supportResp.StatusCode);

        using var adminResp = await adminClient.GetAsync("/admin/customers");
        Assert.Equal(HttpStatusCode.OK, adminResp.StatusCode);
    }

    [Fact]
    public async Task Get_admin_customers_lists_searches_and_reflects_verification_and_block_state()
    {
        await _factory.ResetDatabasesAsync();
        using var anonClient = _factory.CreateClient();
        using var adminClient = _factory.CreateRoleClient("Admin", "admin-1");

        using var reg1 = await anonClient.PostAsJsonAsync(
            "/accounts/customers",
            new RegisterCustomerRequest("alice.smith@paylink.test", "+201000000201", "Alice Smith", "Pass!1234"));
        Assert.Equal(HttpStatusCode.Created, reg1.StatusCode);
        var alice = await reg1.Content.ReadFromJsonAsync<AccountCreatedResult>();
        Assert.NotNull(alice);

        using var reg2 = await anonClient.PostAsJsonAsync(
            "/accounts/customers",
            new RegisterCustomerRequest("bob.jones@paylink.test", "+201000000202", "Bob Jones", "Pass!1234"));
        Assert.Equal(HttpStatusCode.Created, reg2.StatusCode);
        var bob = await reg2.Content.ReadFromJsonAsync<AccountCreatedResult>();
        Assert.NotNull(bob);

        // Also create an agent to ensure agents are NOT returned in /admin/customers
        using var agentResp = await adminClient.PostAsJsonAsync(
            "/admin/accounts/agents",
            new CreateAgentRequest("agent.one@paylink.test", "+201000000203", "Agent One", "Pass!1234", "TERM-201"));
        Assert.Equal(HttpStatusCode.Created, agentResp.StatusCode);

        // List all customers
        var allCustomers = await adminClient.GetFromJsonAsync<List<AdminCustomerSummaryDto>>("/admin/customers", JsonOptions);
        Assert.NotNull(allCustomers);
        Assert.Equal(2, allCustomers.Count);
        Assert.Contains(allCustomers, c => c.UserId == alice.UserId && c.Email == "alice.smith@paylink.test");
        Assert.Contains(allCustomers, c => c.UserId == bob.UserId && c.Email == "bob.jones@paylink.test");

        // Search by name
        var searchByName = await adminClient.GetFromJsonAsync<List<AdminCustomerSummaryDto>>("/admin/customers?query=alice", JsonOptions);
        Assert.NotNull(searchByName);
        var foundAlice = Assert.Single(searchByName);
        Assert.Equal(alice.UserId, foundAlice.UserId);
        Assert.Equal(VerificationLevel.Basic, foundAlice.VerificationLevel);
        Assert.False(foundAlice.IsBlocked);

        // Upgrade verification & block Alice, then verify /admin/customers reflects updated state
        using var verifyResp = await adminClient.PatchAsJsonAsync(
            $"/admin/accounts/customers/{alice.UserId}/verification",
            new { VerificationLevel = VerificationLevel.Verified });
        Assert.Equal(HttpStatusCode.NoContent, verifyResp.StatusCode);

        using var blockResp = await adminClient.PostAsync(
            $"/admin/accounts/customers/{alice.UserId}/block",
            content: null);
        Assert.Equal(HttpStatusCode.NoContent, blockResp.StatusCode);

        var afterUpdate = await adminClient.GetFromJsonAsync<List<AdminCustomerSummaryDto>>(
            $"/admin/customers?query={Uri.EscapeDataString(alice.UserId)}", JsonOptions);
        Assert.NotNull(afterUpdate);
        var updatedAlice = Assert.Single(afterUpdate);
        Assert.Equal(VerificationLevel.Verified, updatedAlice.VerificationLevel);
        Assert.True(updatedAlice.IsBlocked);
    }

    [Fact]
    public async Task Create_support_employee_rejects_non_admin_with_forbidden()
    {
        await _factory.ResetDatabasesAsync();
        using var supportClient = _factory.CreateRoleClient("SupportEmployee", "support-1");

        using var response = await supportClient.PostAsJsonAsync(
            "/admin/accounts/support-employees",
            new
            {
                Email = "new-support@paylink.test",
                PhoneNumber = "+201000000299",
                FullName = "New Support",
                Password = "Pass!1234"
            });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
    }

    [Fact]
    public async Task Get_admin_agents_enforces_admin_only_authorization()
    {
        await _factory.ResetDatabasesAsync();
        using var anonClient = _factory.CreateClient();
        using var customerClient = _factory.CreateRoleClient("Customer", "cust-1");
        using var agentClient = _factory.CreateRoleClient("Agent", "agent-1");
        using var supportClient = _factory.CreateRoleClient("SupportEmployee", "support-1");
        using var adminClient = _factory.CreateRoleClient("Admin", "admin-1");

        using var anonResp = await anonClient.GetAsync("/admin/accounts/agents");
        Assert.Equal(HttpStatusCode.Unauthorized, anonResp.StatusCode);

        using var custResp = await customerClient.GetAsync("/admin/accounts/agents");
        Assert.Equal(HttpStatusCode.Forbidden, custResp.StatusCode);

        using var agentResp = await agentClient.GetAsync("/admin/accounts/agents");
        Assert.Equal(HttpStatusCode.Forbidden, agentResp.StatusCode);

        using var supportResp = await supportClient.GetAsync("/admin/accounts/agents");
        Assert.Equal(HttpStatusCode.Forbidden, supportResp.StatusCode);

        using var adminResp = await adminClient.GetAsync("/admin/accounts/agents");
        Assert.Equal(HttpStatusCode.OK, adminResp.StatusCode);
    }

    [Fact]
    public async Task Get_admin_agents_lists_provisioned_agents_with_terminal_code()
    {
        await _factory.ResetDatabasesAsync();
        using var anonClient = _factory.CreateClient();
        using var adminClient = _factory.CreateRoleClient("Admin", "admin-1");

        using var custResp = await anonClient.PostAsJsonAsync(
            "/accounts/customers",
            new RegisterCustomerRequest("cust@paylink.test", "+201000000210", "Cust User", "Pass!1234"));
        Assert.Equal(HttpStatusCode.Created, custResp.StatusCode);

        using var agent1Resp = await adminClient.PostAsJsonAsync(
            "/admin/accounts/agents",
            new CreateAgentRequest("agent1@paylink.test", "+201000000211", "Agent One", "Pass!1234", "TERM-101"));
        Assert.Equal(HttpStatusCode.Created, agent1Resp.StatusCode);
        var agent1 = await agent1Resp.Content.ReadFromJsonAsync<AccountCreatedResult>();
        Assert.NotNull(agent1);

        using var agent2Resp = await adminClient.PostAsJsonAsync(
            "/admin/accounts/agents",
            new CreateAgentRequest("agent2@paylink.test", "+201000000212", "Agent Two", "Pass!1234", "TERM-102"));
        Assert.Equal(HttpStatusCode.Created, agent2Resp.StatusCode);
        var agent2 = await agent2Resp.Content.ReadFromJsonAsync<AccountCreatedResult>();
        Assert.NotNull(agent2);

        var agents = await adminClient.GetFromJsonAsync<List<AdminAgentSummaryDto>>("/admin/accounts/agents", JsonOptions);
        Assert.NotNull(agents);
        Assert.Equal(2, agents.Count);
        Assert.Contains(agents, a => a.UserId == agent1.UserId && a.Email == "agent1@paylink.test" && a.TerminalCode == "TERM-101");
        Assert.Contains(agents, a => a.UserId == agent2.UserId && a.Email == "agent2@paylink.test" && a.TerminalCode == "TERM-102");
    }
}
