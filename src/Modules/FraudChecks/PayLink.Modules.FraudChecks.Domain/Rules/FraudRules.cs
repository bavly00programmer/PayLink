namespace PayLink.Modules.FraudChecks.Domain.Rules;

public abstract class FraudRule
{
    private FraudRule? _next;

    public FraudRule SetNext(FraudRule next)
    {
        _next = next;
        return next;
    }

    public FraudCheckResult Check(FraudCheckContext context)
    {
        var result = Evaluate(context);
        if (!result.Passed) return result;
        return _next?.Check(context) ?? FraudCheckResult.Pass();
    }

    protected abstract FraudCheckResult Evaluate(FraudCheckContext context);
}

public sealed class BlockedAccountRule : FraudRule
{
    protected override FraudCheckResult Evaluate(FraudCheckContext context)
        => context.IsBlocked
            ? FraudCheckResult.Fail(string.IsNullOrWhiteSpace(context.BlockReason) ? "Account is blocked" : context.BlockReason)
            : FraudCheckResult.Pass();
}

public sealed class AmountLimitsRule(FraudOptions options) : FraudRule
{
    protected override FraudCheckResult Evaluate(FraudCheckContext context)
    {
        if (context.Amount < options.MinPayment)
            return FraudCheckResult.Fail($"Amount is below the minimum of {options.MinPayment}");
        if (context.Amount > options.MaxPayment)
            return FraudCheckResult.Fail($"Amount is above the maximum of {options.MaxPayment}");
        return FraudCheckResult.Pass();
    }
}

public sealed class DailyLimitRule(FraudOptions options) : FraudRule
{
    protected override FraudCheckResult Evaluate(FraudCheckContext context)
    {
        var limit = context.IsVerified ? options.VerifiedDailyLimit : options.BasicDailyLimit;
        return context.TodayTotal + context.Amount > limit
            ? FraudCheckResult.Fail($"Daily limit of {limit} exceeded")
            : FraudCheckResult.Pass();
    }
}

public sealed class VelocityRule(FraudOptions options) : FraudRule
{
    protected override FraudCheckResult Evaluate(FraudCheckContext context)
        => context.PaymentsInLastMinute > options.MaxPaymentsPerMinute
            ? FraudCheckResult.Fail(
                $"Too many payments in a short time; account locked for {options.VelocityLockMinutes} minutes",
                TimeSpan.FromMinutes(options.VelocityLockMinutes))
            : FraudCheckResult.Pass();
}