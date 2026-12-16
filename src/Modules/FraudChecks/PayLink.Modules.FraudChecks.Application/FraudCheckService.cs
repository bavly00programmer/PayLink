using PayLink.Modules.FraudChecks.Domain.Rules;

namespace PayLink.Modules.FraudChecks.Application;

public sealed class FraudCheckService(FraudOptions options) : IFraudCheckService
{
    private readonly FraudOptions _options = options;

    public FraudCheckResult Check(FraudCheckContext context)
        => FraudCheckResult.Pass(); // skeleton: Red
}