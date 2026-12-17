using PayLink.Modules.Accounts.Domain.Enums;

namespace PayLink.Modules.Accounts.Domain.Entities;

/// <summary>
/// Append-only financial movement. Amount is signed and balances are derived by summing
/// entries for the relevant wallet and balance bucket.
/// </summary>
public sealed class LedgerEntry
{
    private LedgerEntry() { }

    public long Id { get; private set; }
    public int WalletId { get; private set; }
    public decimal Amount { get; private set; }
    public LedgerEntryType EntryType { get; private set; }
    public BalanceBucket BalanceBucket { get; private set; }
    public string ReferenceType { get; private set; } = string.Empty;
    public string ReferenceId { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }

    public static LedgerEntry Create(
        int walletId,
        decimal amount,
        LedgerEntryType entryType,
        BalanceBucket balanceBucket,
        string referenceType,
        string referenceId,
        DateTime? createdAtUtc = null)
    {
        if (walletId <= 0) throw new ArgumentOutOfRangeException(nameof(walletId));
        if (amount == 0m) throw new ArgumentOutOfRangeException(nameof(amount), "Ledger amount cannot be zero.");
        if (string.IsNullOrWhiteSpace(referenceType)) throw new ArgumentException("Reference type is required.", nameof(referenceType));
        if (string.IsNullOrWhiteSpace(referenceId)) throw new ArgumentException("Reference id is required.", nameof(referenceId));

        return new LedgerEntry
        {
            WalletId = walletId,
            Amount = decimal.Round(amount, 2, MidpointRounding.ToEven),
            EntryType = entryType,
            BalanceBucket = balanceBucket,
            ReferenceType = referenceType.Trim(),
            ReferenceId = referenceId.Trim(),
            CreatedAtUtc = DateTime.SpecifyKind(createdAtUtc ?? DateTime.UtcNow, DateTimeKind.Utc)
        };
    }
}
