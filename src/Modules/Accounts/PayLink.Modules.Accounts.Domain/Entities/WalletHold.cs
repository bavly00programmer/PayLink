using PayLink.Modules.Accounts.Domain.Enums;

namespace PayLink.Modules.Accounts.Domain.Entities;

public sealed class WalletHold
{
    private WalletHold() { }

    public long Id { get; private set; }
    public int WalletId { get; private set; }
    public string PaymentReference { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public WalletHoldStatus Status { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }

    public static WalletHold Create(int walletId, string paymentReference, decimal amount, DateTime? createdAtUtc = null)
    {
        if (walletId <= 0) throw new ArgumentOutOfRangeException(nameof(walletId));
        if (string.IsNullOrWhiteSpace(paymentReference)) throw new ArgumentException("Payment reference is required.", nameof(paymentReference));
        if (amount <= 0m) throw new ArgumentOutOfRangeException(nameof(amount));

        return new WalletHold
        {
            WalletId = walletId,
            PaymentReference = paymentReference.Trim(),
            Amount = decimal.Round(amount, 2, MidpointRounding.ToEven),
            Status = WalletHoldStatus.Active,
            CreatedAtUtc = DateTime.SpecifyKind(createdAtUtc ?? DateTime.UtcNow, DateTimeKind.Utc)
        };
    }

    public bool Capture(DateTime? completedAtUtc = null)
    {
        if (Status != WalletHoldStatus.Active) return false;
        Status = WalletHoldStatus.Captured;
        CompletedAtUtc = DateTime.SpecifyKind(completedAtUtc ?? DateTime.UtcNow, DateTimeKind.Utc);
        return true;
    }

    public bool Release(DateTime? completedAtUtc = null)
    {
        if (Status != WalletHoldStatus.Active) return false;
        Status = WalletHoldStatus.Released;
        CompletedAtUtc = DateTime.SpecifyKind(completedAtUtc ?? DateTime.UtcNow, DateTimeKind.Utc);
        return true;
    }
}
