using PayLink.Modules.Accounts.Domain.Enums;

namespace PayLink.Modules.Accounts.Domain.Entities;

public sealed class CustomerProfile
{
    private CustomerProfile() { }

    public int Id { get; private set; }
    public string UserId { get; private set; } = string.Empty;
    public VerificationLevel VerificationLevel { get; private set; } = VerificationLevel.Basic;
    public DateTime CreatedAtUtc { get; private set; }

    public static CustomerProfile Create(string userId, DateTime? createdAtUtc = null)
    {
        if (string.IsNullOrWhiteSpace(userId))
            throw new ArgumentException("User id is required.", nameof(userId));

        return new CustomerProfile
        {
            UserId = userId,
            VerificationLevel = VerificationLevel.Basic,
            CreatedAtUtc = DateTime.SpecifyKind(createdAtUtc ?? DateTime.UtcNow, DateTimeKind.Utc)
        };
    }

    public void UpgradeToVerified()
        => VerificationLevel = VerificationLevel.Verified;
}
