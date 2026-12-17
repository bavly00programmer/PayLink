using PayLink.Modules.FraudChecks.Domain.Rules;

namespace PayLink.Modules.FraudChecks.Application;

public interface IFraudCheckService
{
    FraudCheckResult Check(FraudCheckContext context);
}