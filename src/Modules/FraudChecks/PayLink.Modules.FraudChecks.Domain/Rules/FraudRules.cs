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
        => throw new NotImplementedException();
}

public sealed class AmountLimitsRule(FraudOptions options) : FraudRule
{
    protected override FraudCheckResult Evaluate(FraudCheckContext context)
        => throw new NotImplementedException();
}

public sealed class DailyLimitRule(FraudOptions options) : FraudRule
{
    protected override FraudCheckResult Evaluate(FraudCheckContext context)
        => throw new NotImplementedException();
}

public sealed class VelocityRule(FraudOptions options) : FraudRule
{
    protected override FraudCheckResult Evaluate(FraudCheckContext context)
        => throw new NotImplementedException();
}