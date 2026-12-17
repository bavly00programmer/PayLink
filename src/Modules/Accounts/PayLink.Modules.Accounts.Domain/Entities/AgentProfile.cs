namespace PayLink.Modules.Accounts.Domain.Entities;

public sealed class AgentProfile
{
    private AgentProfile() { }

    public int Id { get; private set; }
    public string UserId { get; private set; } = string.Empty;
    public string TerminalCode { get; private set; } = string.Empty;
    public DateTime CreatedAtUtc { get; private set; }

    public static AgentProfile Create(string userId, string terminalCode, DateTime? createdAtUtc = null)
    {
        if (string.IsNullOrWhiteSpace(userId))
            throw new ArgumentException("User id is required.", nameof(userId));
        if (string.IsNullOrWhiteSpace(terminalCode))
            throw new ArgumentException("Terminal code is required.", nameof(terminalCode));

        return new AgentProfile
        {
            UserId = userId,
            TerminalCode = terminalCode.Trim(),
            CreatedAtUtc = DateTime.SpecifyKind(createdAtUtc ?? DateTime.UtcNow, DateTimeKind.Utc)
        };
    }

    public void ChangeTerminalCode(string terminalCode)
    {
        if (string.IsNullOrWhiteSpace(terminalCode))
            throw new ArgumentException("Terminal code is required.", nameof(terminalCode));

        TerminalCode = terminalCode.Trim();
    }
}
