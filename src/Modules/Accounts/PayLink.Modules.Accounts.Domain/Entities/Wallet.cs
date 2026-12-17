namespace PayLink.Modules.Accounts.Domain.Entities;

public sealed class Wallet
{
    private Wallet() { }

    public int Id { get; private set; }
    public string OwnerUserId { get; private set; } = string.Empty;
    public string Currency { get; private set; } = "EGP";
    public int LockVersion { get; private set; }
    public DateTime CreatedAtUtc { get; private set; }

    public static Wallet Create(string ownerUserId, DateTime? createdAtUtc = null)
    {
        if (string.IsNullOrWhiteSpace(ownerUserId))
            throw new ArgumentException("Wallet owner is required.", nameof(ownerUserId));

        return new Wallet
        {
            OwnerUserId = ownerUserId,
            Currency = "EGP",
            LockVersion = 0,
            CreatedAtUtc = DateTime.SpecifyKind(createdAtUtc ?? DateTime.UtcNow, DateTimeKind.Utc)
        };
    }
}
