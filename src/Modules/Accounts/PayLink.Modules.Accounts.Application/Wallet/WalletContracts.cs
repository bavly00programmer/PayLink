using PayLink.Modules.Accounts.Domain.Enums;

namespace PayLink.Modules.Accounts.Application.Wallet;

public sealed record WalletBalanceDto(string OwnerUserId, string Currency, decimal AvailableBalance, decimal HeldBalance);
public sealed record LedgerEntryDto(long Id, decimal Amount, LedgerEntryType EntryType, BalanceBucket BalanceBucket, string ReferenceType, string ReferenceId, DateTime CreatedAtUtc);
public sealed record WalletTopUpRequest(decimal Amount, TopUpMethod Method);
public sealed record WalletTopUpResult(string Reference, decimal Amount, string Status, DateTime CompletedAtUtc);

public interface IWalletService
{
    Task<WalletBalanceDto?> GetBalanceAsync(string ownerUserId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<LedgerEntryDto>> GetLedgerAsync(string ownerUserId, CancellationToken cancellationToken = default);
    Task<WalletTopUpResult> TopUpAsync(string ownerUserId, decimal amount, TopUpMethod method, string? agentUserId = null, CancellationToken cancellationToken = default);
}
