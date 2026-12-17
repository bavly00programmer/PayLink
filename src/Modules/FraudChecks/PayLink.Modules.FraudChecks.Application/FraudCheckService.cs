using PayLink.Modules.FraudChecks.Domain.Rules;

namespace PayLink.Modules.FraudChecks.Application;

public sealed class FraudCheckService : IFraudCheckService
{
    private readonly FraudRule _chain;

    public FraudCheckService(FraudOptions options)
    {
        // Chain of Responsibility: the first failing rule stops the chain.
        var blocked = new BlockedAccountRule();
        blocked
            .SetNext(new AmountLimitsRule(options))
            .SetNext(new DailyLimitRule(options))
            .SetNext(new VelocityRule(options));

        _chain = blocked;
    }

    public FraudCheckResult Check(FraudCheckContext context)
        => _chain.Check(context);
}