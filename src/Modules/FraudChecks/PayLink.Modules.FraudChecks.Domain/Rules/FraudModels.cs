namespace PayLink.Modules.FraudChecks.Domain.Rules;

public sealed record FraudCheckContext(
    string CustomerId,
    decimal Amount,
    bool IsVerified,
    decimal TodayTotal,
    int PaymentsInLastMinute,
    bool IsBlocked);

public sealed record FraudCheckResult(bool Passed, string? Reason)
{
    public static FraudCheckResult Pass() => new(true, null);
    public static FraudCheckResult Fail(string reason) => new(false, reason);
}

public sealed class FraudOptions
{
    public decimal MinPayment { get; init; } = 5m;
    public decimal MaxPayment { get; init; } = 10_000m;
    public decimal BasicDailyLimit { get; init; } = 5_000m;
    public decimal VerifiedDailyLimit { get; init; } = 30_000m;
    public int MaxPaymentsPerMinute { get; init; } = 5;
}