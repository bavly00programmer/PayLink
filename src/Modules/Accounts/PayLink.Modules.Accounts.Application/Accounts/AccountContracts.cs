using PayLink.Modules.Accounts.Domain.Enums;

namespace PayLink.Modules.Accounts.Application.Accounts;

public sealed record RegisterCustomerRequest(string Email, string PhoneNumber, string FullName, string Password);
public sealed record CreateAgentRequest(string Email, string PhoneNumber, string FullName, string Password, string TerminalCode);
public sealed record CreateSupportEmployeeRequest(string Email, string PhoneNumber, string FullName, string Password);
public sealed record AccountCreatedResult(string UserId, string Email, string FullName, string AccountType);
public sealed record AccountSummaryDto(string UserId, string Email, string FullName, string AccountType, VerificationLevel? VerificationLevel);
public sealed record AccountIdentityDto(string UserId, string Email, string FullName);
public sealed record AgentCustomerLookupDto(
    string UserId,
    string Email,
    string FullName,
    string AccountType,
    VerificationLevel? VerificationLevel,
    decimal AvailableBalance,
    decimal HeldBalance,
    string Currency,
    bool IsBlocked,
    DateTime? BlockedUntilUtc);
public sealed record AdminCustomerSummaryDto(
    string UserId,
    string Email,
    string FullName,
    string? PhoneNumber,
    VerificationLevel VerificationLevel,
    bool IsBlocked,
    DateTime? BlockedUntilUtc,
    DateTime CreatedAtUtc);
public sealed record AdminAgentSummaryDto(
    string UserId,
    string Email,
    string FullName,
    string? PhoneNumber,
    string TerminalCode,
    bool IsBlocked,
    DateTime? BlockedUntilUtc,
    DateTime CreatedAtUtc);

public interface IAccountManagementService
{
    Task<AccountCreatedResult> RegisterCustomerAsync(RegisterCustomerRequest request, CancellationToken cancellationToken = default);
    Task<AccountCreatedResult> CreateAgentAsync(CreateAgentRequest request, CancellationToken cancellationToken = default);
    Task<AccountCreatedResult> CreateSupportEmployeeAsync(CreateSupportEmployeeRequest request, CancellationToken cancellationToken = default);
    Task UpgradeCustomerVerificationAsync(string customerId, VerificationLevel level, CancellationToken cancellationToken = default);
    Task BlockCustomerAsync(string customerId, CancellationToken cancellationToken = default);
    Task UnblockCustomerAsync(string customerId, CancellationToken cancellationToken = default);
    Task<AccountSummaryDto?> GetAccountAsync(string userId, CancellationToken cancellationToken = default);
    Task<AgentCustomerLookupDto?> LookupCustomerAsync(string query, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AdminCustomerSummaryDto>> SearchCustomersAsync(string? query, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AdminAgentSummaryDto>> ListAgentsAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyDictionary<string, AccountIdentityDto>> GetAccountIdentitiesAsync(IEnumerable<string> userIds, CancellationToken cancellationToken = default);
}
