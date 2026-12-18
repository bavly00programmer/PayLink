using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using PayLink.Modules.Accounts.Application.Accounts;
using PayLink.Modules.Accounts.Application.Wallet;
using PayLink.Modules.Accounts.Domain.Enums;
using PayLink.Modules.Audit.Application.Auditing;

namespace PayLink.Api.Endpoints;

public sealed record AccountLoginRequest(string Email, string Password);
public sealed record UpgradeVerificationRequest(VerificationLevel VerificationLevel);
public sealed record AgentCashTopUpRequest(string CustomerId, decimal Amount);

public static class AccountEndpoints
{
    public static IEndpointRouteBuilder MapPayLinkAccounts(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/accounts/login", async (
            AccountLoginRequest request,
            UserManager<PayLink.Modules.Accounts.Infrastructure.Persistence.ApplicationUser> userManager,
            SignInManager<PayLink.Modules.Accounts.Infrastructure.Persistence.ApplicationUser> signInManager,
            TimeProvider clock) =>
        {
            var user = await userManager.FindByEmailAsync(request.Email);
            if (user is null || !await userManager.CheckPasswordAsync(user, request.Password))
                return Results.Unauthorized();

            if (user.IsBlocked || (user.BlockedUntilUtc.HasValue && user.BlockedUntilUtc.Value > clock.GetUtcNow().UtcDateTime))
                return Results.Forbid();

            var principal = await signInManager.CreateUserPrincipalAsync(user);
            return Results.SignIn(principal, authenticationScheme: IdentityConstants.BearerScheme);
        })
        .WithName("Login")
        .AllowAnonymous();

        endpoints.MapPost("/accounts/customers", async (
            RegisterCustomerRequest request,
            IAccountManagementService accounts,
            CancellationToken cancellationToken) =>
        {
            var created = await accounts.RegisterCustomerAsync(request, cancellationToken);
            return Results.Created("/accounts/me", created);
        })
        .WithName("RegisterCustomer")
        .AllowAnonymous();

        endpoints.MapPost("/admin/accounts/agents", async (
            CreateAgentRequest request,
            ClaimsPrincipal user,
            IAccountManagementService accounts,
            IAuditLogger audit,
            TimeProvider clock,
            CancellationToken cancellationToken) =>
        {
            var created = await accounts.CreateAgentAsync(request, cancellationToken);
            await audit.LogAsync(new AuditEntry(
                GetUserId(user) ?? "admin",
                "AgentCreated",
                "Agent",
                created.UserId,
                clock.GetUtcNow(),
                $"Email={created.Email};TerminalCode={request.TerminalCode}"), cancellationToken);
            return Results.Created("/accounts/me", created);
        })
        .WithName("CreateAgent")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        endpoints.MapGet("/admin/accounts/agents", async (
            IAccountManagementService accounts,
            CancellationToken cancellationToken) =>
        {
            var agents = await accounts.ListAgentsAsync(cancellationToken);
            return Results.Ok(agents);
        })
        .WithName("ListAdminAgents")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        endpoints.MapPost("/admin/accounts/support-employees", async (
            CreateSupportEmployeeRequest request,
            ClaimsPrincipal user,
            IAccountManagementService accounts,
            IAuditLogger audit,
            TimeProvider clock,
            CancellationToken cancellationToken) =>
        {
            var created = await accounts.CreateSupportEmployeeAsync(request, cancellationToken);
            await audit.LogAsync(new AuditEntry(
                GetUserId(user) ?? "admin",
                "SupportEmployeeCreated",
                "SupportEmployee",
                created.UserId,
                clock.GetUtcNow(),
                $"Email={created.Email}"), cancellationToken);
            return Results.Created("/accounts/me", created);
        })
        .WithName("CreateSupportEmployee")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        endpoints.MapPatch("/admin/accounts/customers/{customerId}/verification", async (
            string customerId,
            UpgradeVerificationRequest request,
            ClaimsPrincipal user,
            IAccountManagementService accounts,
            IAuditLogger audit,
            TimeProvider clock,
            CancellationToken cancellationToken) =>
        {
            await accounts.UpgradeCustomerVerificationAsync(customerId, request.VerificationLevel, cancellationToken);
            await audit.LogAsync(new AuditEntry(
                GetUserId(user) ?? "admin",
                "CustomerVerificationUpdated",
                "Customer",
                customerId,
                clock.GetUtcNow(),
                $"VerificationLevel={request.VerificationLevel}"), cancellationToken);
            return Results.NoContent();
        })
        .WithName("UpgradeCustomerVerification")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        endpoints.MapPost("/admin/accounts/customers/{customerId}/block", (
            string customerId,
            ClaimsPrincipal user,
            IAccountManagementService accounts,
            IAuditLogger audit,
            TimeProvider clock,
            CancellationToken cancellationToken) =>
            SetCustomerBlockAsync(customerId, block: true, user, accounts, audit, clock, cancellationToken))
        .WithName("BlockCustomer")
        .RequireAuthorization(policy => policy.RequireRole("Admin", "SupportEmployee"));

        endpoints.MapPost("/admin/accounts/customers/{customerId}/unblock", (
            string customerId,
            ClaimsPrincipal user,
            IAccountManagementService accounts,
            IAuditLogger audit,
            TimeProvider clock,
            CancellationToken cancellationToken) =>
            SetCustomerBlockAsync(customerId, block: false, user, accounts, audit, clock, cancellationToken))
        .WithName("UnblockCustomer")
        .RequireAuthorization(policy => policy.RequireRole("Admin", "SupportEmployee"));

        endpoints.MapGet("/admin/customers", async (
            string? query,
            IAccountManagementService accounts,
            CancellationToken cancellationToken) =>
        {
            var customers = await accounts.SearchCustomersAsync(query, cancellationToken);
            return Results.Ok(customers);
        })
        .WithName("ListAdminCustomers")
        .RequireAuthorization(policy => policy.RequireRole("Admin", "SupportEmployee"));

        endpoints.MapGet("/accounts/me", async (
            ClaimsPrincipal user,
            IAccountManagementService accounts,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(user);
            if (userId is null) return Results.Unauthorized();

            var account = await accounts.GetAccountAsync(userId, cancellationToken);
            return account is null ? Results.NotFound() : Results.Ok(account);
        })
        .WithName("GetMyAccount")
        .RequireAuthorization();

        endpoints.MapGet("/wallet", async (
            ClaimsPrincipal user,
            IWalletService wallets,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(user);
            if (userId is null) return Results.Unauthorized();

            var balance = await wallets.GetBalanceAsync(userId, cancellationToken);
            return balance is null ? Results.NotFound() : Results.Ok(balance);
        })
        .WithName("GetMyWallet")
        .RequireAuthorization();

        endpoints.MapGet("/wallet/ledger", async (
            ClaimsPrincipal user,
            IWalletService wallets,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(user);
            if (userId is null) return Results.Unauthorized();

            return Results.Ok(await wallets.GetLedgerAsync(userId, cancellationToken));
        })
        .WithName("GetMyWalletLedger")
        .RequireAuthorization();

        endpoints.MapPost("/wallet/top-ups", async (
            WalletTopUpRequest request,
            ClaimsPrincipal user,
            IWalletService wallets,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(user);
            if (userId is null) return Results.Unauthorized();
            if (request.Method != TopUpMethod.SimulatedCard)
                return Results.BadRequest(new { message = "Customers can use the simulated-card top-up route. Agent cash top-ups must be submitted by an agent." });

            var result = await wallets.TopUpAsync(userId, request.Amount, TopUpMethod.SimulatedCard, cancellationToken: cancellationToken);
            return Results.Ok(result);
        })
        .WithName("TopUpMyWallet")
        .RequireAuthorization();

        endpoints.MapGet("/agents/customers/lookup", async (
            string? query,
            IAccountManagementService accounts,
            CancellationToken cancellationToken) =>
        {
            if (string.IsNullOrWhiteSpace(query))
                return Results.BadRequest(new { message = "Customer email or ID is required." });

            var customer = await accounts.LookupCustomerAsync(query, cancellationToken);
            return customer is null ? Results.NotFound() : Results.Ok(customer);
        })
        .WithName("LookupCustomerForAgent")
        .RequireAuthorization(policy => policy.RequireRole("Agent"));

        endpoints.MapPost("/agents/wallet-top-ups", async (
            AgentCashTopUpRequest request,
            ClaimsPrincipal user,
            IWalletService wallets,
            CancellationToken cancellationToken) =>
        {
            var agentUserId = GetUserId(user);
            if (agentUserId is null) return Results.Unauthorized();

            var result = await wallets.TopUpAsync(
                request.CustomerId, request.Amount, TopUpMethod.AgentCash, agentUserId, cancellationToken);
            return Results.Ok(result);
        })
        .WithName("AgentCashTopUp")
        .RequireAuthorization(policy => policy.RequireRole("Agent"));

        return endpoints;
    }

    private static async Task<IResult> SetCustomerBlockAsync(
        string customerId,
        bool block,
        ClaimsPrincipal user,
        IAccountManagementService accounts,
        IAuditLogger audit,
        TimeProvider clock,
        CancellationToken cancellationToken)
    {
        try
        {
            if (block)
                await accounts.BlockCustomerAsync(customerId, cancellationToken);
            else
                await accounts.UnblockCustomerAsync(customerId, cancellationToken);
        }
        catch (KeyNotFoundException)
        {
            return Results.NotFound();
        }

        await audit.LogAsync(new AuditEntry(
            GetUserId(user) ?? "admin",
            block ? "CustomerBlocked" : "CustomerUnblocked",
            "Customer",
            customerId,
            clock.GetUtcNow(),
            block ? "Blocked=true" : "Blocked=false"), cancellationToken);
        return Results.NoContent();
    }

    private static string? GetUserId(ClaimsPrincipal user)
        => user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
}
