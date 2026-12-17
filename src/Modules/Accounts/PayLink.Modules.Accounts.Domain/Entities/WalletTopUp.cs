using PayLink.Modules.Accounts.Domain.Enums;

namespace PayLink.Modules.Accounts.Domain.Entities;

public sealed class WalletTopUp
{
    private WalletTopUp() { }

    public long Id { get; private set; }
    public int WalletId { get; private set; }
    public string? AgentUserId { get; private set; }
    public decimal Amount { get; private set; }
    public TopUpMethod Method { get; private set; }
    public TopUpStatus Status { get; private set; }
    public string Reference { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }
    public DateTime? CompletedAtUtc { get; private set; }

    public static WalletTopUp Complete(
        int walletId,
        decimal amount,
        TopUpMethod method,
        string reference,
        string? agentUserId = null,
        DateTime? createdAtUtc = null)
    {
        if (walletId <= 0) throw new ArgumentOutOfRangeException(nameof(walletId));
        if (amount <= 0m) throw new ArgumentOutOfRangeException(nameof(amount));
        if (string.IsNullOrWhiteSpace(reference)) throw new ArgumentException("Top-up reference is required.", nameof(reference));
        if (method == TopUpMethod.AgentCash && string.IsNullOrWhiteSpace(agentUserId))
            throw new ArgumentException("Agent id is required for agent cash top-ups.", nameof(agentUserId));
        if (method == TopUpMethod.SimulatedCard && agentUserId is not null)
            throw new ArgumentException("Agent id must be omitted for simulated card top-ups.", nameof(agentUserId));

        var created = DateTime.SpecifyKind(createdAtUtc ?? DateTime.UtcNow, DateTimeKind.Utc);
        return new WalletTopUp
        {
            WalletId = walletId,
            Amount = decimal.Round(amount, 2, MidpointRounding.ToEven),
            Method = method,
            Status = TopUpStatus.Completed,
            Reference = reference.Trim(),
            AgentUserId = agentUserId,
            CreatedAtUtc = created,
            CompletedAtUtc = created
        };
    }
}
