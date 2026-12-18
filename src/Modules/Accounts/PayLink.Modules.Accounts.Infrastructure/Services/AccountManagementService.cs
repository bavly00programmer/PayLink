using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Accounts.Application.Accounts;
using PayLink.Modules.Accounts.Application.Wallet;
using PayLink.Modules.Accounts.Domain.Entities;
using PayLink.Modules.Accounts.Domain.Enums;
using PayLink.Modules.Accounts.Infrastructure.Persistence;

namespace PayLink.Modules.Accounts.Infrastructure.Services;

public sealed class AccountManagementService(
    AccountsDbContext db,
    UserManager<ApplicationUser> userManager,
    RoleManager<IdentityRole> roleManager,
    IWalletService wallets,
    TimeProvider clock) : IAccountManagementService
{
    private const string CustomerRole = "Customer";
    private const string AgentRole = "Agent";
    private const string SupportEmployeeRole = "SupportEmployee";

    public async Task<AccountCreatedResult> RegisterCustomerAsync(
        RegisterCustomerRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateCommon(request.Email, request.PhoneNumber, request.FullName, request.Password);
        cancellationToken.ThrowIfCancellationRequested();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var user = new ApplicationUser
        {
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            PhoneNumber = request.PhoneNumber.Trim(),
            FullName = request.FullName.Trim(),
            EmailConfirmed = false
        };

        var createResult = await userManager.CreateAsync(user, request.Password);
        EnsureSuccess(createResult, "Customer registration failed.");

        await EnsureRoleAsync(CustomerRole);
        var roleResult = await userManager.AddToRoleAsync(user, CustomerRole);
        EnsureSuccess(roleResult, "Could not assign the Customer role.");

        db.CustomerProfiles.Add(CustomerProfile.Create(user.Id, clock.GetUtcNow().UtcDateTime));
        db.Wallets.Add(Wallet.Create(user.Id, clock.GetUtcNow().UtcDateTime));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new AccountCreatedResult(user.Id, user.Email!, user.FullName, "Customer");
    }

    public async Task<AccountCreatedResult> CreateAgentAsync(
        CreateAgentRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateCommon(request.Email, request.PhoneNumber, request.FullName, request.Password);
        if (string.IsNullOrWhiteSpace(request.TerminalCode))
            throw new ArgumentException("Terminal code is required.", nameof(request.TerminalCode));

        cancellationToken.ThrowIfCancellationRequested();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var user = new ApplicationUser
        {
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            PhoneNumber = request.PhoneNumber.Trim(),
            FullName = request.FullName.Trim(),
            EmailConfirmed = false
        };

        var createResult = await userManager.CreateAsync(user, request.Password);
        EnsureSuccess(createResult, "Agent creation failed.");

        await EnsureRoleAsync(AgentRole);
        var roleResult = await userManager.AddToRoleAsync(user, AgentRole);
        EnsureSuccess(roleResult, "Could not assign the Agent role.");

        db.AgentProfiles.Add(AgentProfile.Create(user.Id, request.TerminalCode, clock.GetUtcNow().UtcDateTime));
        db.Wallets.Add(Wallet.Create(user.Id, clock.GetUtcNow().UtcDateTime));
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        return new AccountCreatedResult(user.Id, user.Email!, user.FullName, "Agent");
    }

    public async Task<AccountCreatedResult> CreateSupportEmployeeAsync(
        CreateSupportEmployeeRequest request,
        CancellationToken cancellationToken = default)
    {
        ValidateCommon(request.Email, request.PhoneNumber, request.FullName, request.Password);
        cancellationToken.ThrowIfCancellationRequested();

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);

        var user = new ApplicationUser
        {
            UserName = request.Email.Trim(),
            Email = request.Email.Trim(),
            PhoneNumber = request.PhoneNumber.Trim(),
            FullName = request.FullName.Trim(),
            EmailConfirmed = false
        };

        var createResult = await userManager.CreateAsync(user, request.Password);
        EnsureSuccess(createResult, "SupportEmployee creation failed.");

        await EnsureRoleAsync(SupportEmployeeRole);
        var roleResult = await userManager.AddToRoleAsync(user, SupportEmployeeRole);
        EnsureSuccess(roleResult, "Could not assign the SupportEmployee role.");

        await transaction.CommitAsync(cancellationToken);

        return new AccountCreatedResult(user.Id, user.Email!, user.FullName, SupportEmployeeRole);
    }

    public async Task UpgradeCustomerVerificationAsync(
        string customerId,
        VerificationLevel level,
        CancellationToken cancellationToken = default)
    {
        if (!Enum.IsDefined(level))
            throw new ArgumentOutOfRangeException(nameof(level));

        var customer = await db.CustomerProfiles.SingleOrDefaultAsync(x => x.UserId == customerId, cancellationToken)
            ?? throw new KeyNotFoundException($"Customer '{customerId}' was not found.");

        if (level == VerificationLevel.Verified)
            customer.UpgradeToVerified();

        await db.SaveChangesAsync(cancellationToken);
    }

    public Task BlockCustomerAsync(string customerId, CancellationToken cancellationToken = default)
        => SetCustomerBlockStateAsync(customerId, isBlocked: true, cancellationToken);

    public Task UnblockCustomerAsync(string customerId, CancellationToken cancellationToken = default)
        => SetCustomerBlockStateAsync(customerId, isBlocked: false, cancellationToken);

    private async Task SetCustomerBlockStateAsync(
        string customerId,
        bool isBlocked,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(customerId))
            throw new ArgumentException("Customer id is required.", nameof(customerId));

        var exists = await db.CustomerProfiles.AsNoTracking().AnyAsync(x => x.UserId == customerId, cancellationToken);
        var user = exists
            ? await db.Users.SingleOrDefaultAsync(x => x.Id == customerId, cancellationToken)
            : null;
        if (user is null)
            throw new KeyNotFoundException($"Customer '{customerId}' was not found.");

        user.IsBlocked = isBlocked;
        if (!isBlocked)
            user.BlockedUntilUtc = null;

        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<AccountSummaryDto?> GetAccountAsync(string userId, CancellationToken cancellationToken = default)
    {
        var user = await db.Users.AsNoTracking().SingleOrDefaultAsync(x => x.Id == userId, cancellationToken);
        if (user is null) return null;

        var customer = await db.CustomerProfiles.AsNoTracking()
            .SingleOrDefaultAsync(x => x.UserId == userId, cancellationToken);
        var agentExists = await db.AgentProfiles.AsNoTracking().AnyAsync(x => x.UserId == userId, cancellationToken);

        string accountType;
        if (customer is not null)
        {
            accountType = CustomerRole;
        }
        else if (agentExists)
        {
            accountType = AgentRole;
        }
        else
        {
            var roles = await userManager.GetRolesAsync(user);
            accountType = roles.Contains("Admin")
                ? "Admin"
                : roles.Contains("SupportEmployee")
                    ? "SupportEmployee"
                    : "User";
        }

        return new AccountSummaryDto(
            user.Id,
            user.Email ?? string.Empty,
            user.FullName,
            accountType,
            customer?.VerificationLevel);
    }

    public async Task<AgentCustomerLookupDto?> LookupCustomerAsync(string query, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(query))
            return null;

        var trimmed = query.Trim();
        var normalizedEmail = userManager.NormalizeEmail(trimmed);

        var user = await db.Users.AsNoTracking()
            .FirstOrDefaultAsync(
                x => x.Id == trimmed || (normalizedEmail != null && x.NormalizedEmail == normalizedEmail),
                cancellationToken);
        if (user is null)
            return null;

        var customer = await db.CustomerProfiles.AsNoTracking()
            .SingleOrDefaultAsync(x => x.UserId == user.Id, cancellationToken);
        if (customer is null)
            return null;

        var wallet = await wallets.GetBalanceAsync(user.Id, cancellationToken);
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var isBlocked = user.IsBlocked || (user.BlockedUntilUtc.HasValue && user.BlockedUntilUtc.Value > nowUtc);

        return new AgentCustomerLookupDto(
            user.Id,
            user.Email ?? string.Empty,
            user.FullName,
            CustomerRole,
            customer.VerificationLevel,
            wallet?.AvailableBalance ?? 0m,
            wallet?.HeldBalance ?? 0m,
            wallet?.Currency ?? "EGP",
            isBlocked,
            user.BlockedUntilUtc);
    }

    public async Task<IReadOnlyList<AdminCustomerSummaryDto>> SearchCustomersAsync(
        string? query,
        CancellationToken cancellationToken = default)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        var customersQuery =
            from customer in db.CustomerProfiles.AsNoTracking()
            join user in db.Users.AsNoTracking() on customer.UserId equals user.Id
            select new { customer, user };

        if (!string.IsNullOrWhiteSpace(query))
        {
            var trimmed = query.Trim();
            var lowered = trimmed.ToLowerInvariant();
            customersQuery = customersQuery.Where(x =>
                x.user.Id == trimmed
                || (x.user.Email != null && x.user.Email.ToLower().Contains(lowered))
                || x.user.FullName.ToLower().Contains(lowered)
                || (x.user.PhoneNumber != null && x.user.PhoneNumber.ToLower().Contains(lowered)));
        }

        var rows = await customersQuery
            .OrderByDescending(x => x.customer.CreatedAtUtc)
            .ThenBy(x => x.user.Email)
            .Select(x => new AdminCustomerSummaryDto(
                x.user.Id,
                x.user.Email ?? string.Empty,
                x.user.FullName,
                x.user.PhoneNumber,
                x.customer.VerificationLevel,
                x.user.IsBlocked || (x.user.BlockedUntilUtc.HasValue && x.user.BlockedUntilUtc.Value > nowUtc),
                x.user.BlockedUntilUtc,
                x.customer.CreatedAtUtc))
            .ToListAsync(cancellationToken);

        return rows;
    }

    public async Task<IReadOnlyList<AdminAgentSummaryDto>> ListAgentsAsync(CancellationToken cancellationToken = default)
    {
        var nowUtc = clock.GetUtcNow().UtcDateTime;
        return await (
            from agent in db.AgentProfiles.AsNoTracking()
            join user in db.Users.AsNoTracking() on agent.UserId equals user.Id
            orderby agent.CreatedAtUtc descending, user.Email
            select new AdminAgentSummaryDto(
                user.Id,
                user.Email ?? string.Empty,
                user.FullName,
                user.PhoneNumber,
                agent.TerminalCode,
                user.IsBlocked || (user.BlockedUntilUtc.HasValue && user.BlockedUntilUtc.Value > nowUtc),
                user.BlockedUntilUtc,
                agent.CreatedAtUtc))
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyDictionary<string, AccountIdentityDto>> GetAccountIdentitiesAsync(
        IEnumerable<string> userIds,
        CancellationToken cancellationToken = default)
    {
        var ids = userIds
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        if (ids.Count == 0)
            return new Dictionary<string, AccountIdentityDto>(StringComparer.Ordinal);

        var rows = await db.Users.AsNoTracking()
            .Where(x => ids.Contains(x.Id))
            .Select(x => new AccountIdentityDto(x.Id, x.Email ?? string.Empty, x.FullName))
            .ToListAsync(cancellationToken);

        return rows.ToDictionary(x => x.UserId, StringComparer.Ordinal);
    }

    private async Task EnsureRoleAsync(string roleName)
    {
        if (await roleManager.RoleExistsAsync(roleName)) return;
        var result = await roleManager.CreateAsync(new IdentityRole(roleName));
        EnsureSuccess(result, $"Could not create role '{roleName}'.");
    }

    private static void ValidateCommon(string email, string phoneNumber, string fullName, string password)
    {
        if (string.IsNullOrWhiteSpace(email)) throw new ArgumentException("Email is required.", nameof(email));
        if (string.IsNullOrWhiteSpace(phoneNumber)) throw new ArgumentException("Phone number is required.", nameof(phoneNumber));
        if (string.IsNullOrWhiteSpace(fullName)) throw new ArgumentException("Full name is required.", nameof(fullName));
        if (string.IsNullOrWhiteSpace(password)) throw new ArgumentException("Password is required.", nameof(password));
    }

    private static void EnsureSuccess(IdentityResult result, string message)
    {
        if (result.Succeeded) return;
        var errors = string.Join("; ", result.Errors.Select(x => $"{x.Code}: {x.Description}"));
        throw new InvalidOperationException($"{message} {errors}");
    }
}
