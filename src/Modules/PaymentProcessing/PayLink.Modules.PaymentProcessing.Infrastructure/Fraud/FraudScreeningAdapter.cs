using PayLink.Modules.FraudChecks.Application;
using PayLink.Modules.FraudChecks.Domain.Rules;
using PayLink.Modules.PaymentProcessing.Application.Payments;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Fraud;

/// <summary>
/// Anti-corruption layer between Payment Processing and Fraud Checks:
/// gathers the facts the rule chain needs and translates the result back into this module's port.
/// </summary>
public sealed class FraudScreeningAdapter : IFraudScreening
{
    private readonly IFraudCheckService _fraudChecks;
    private readonly ICustomerRiskProfileProvider _profiles;
    private readonly IPaymentActivityReader _activity;

    public FraudScreeningAdapter(
        IFraudCheckService fraudChecks,
        ICustomerRiskProfileProvider profiles,
        IPaymentActivityReader activity)
    {
        _fraudChecks = fraudChecks;
        _profiles = profiles;
        _activity = activity;
    }

    public async Task<FraudScreeningResult> ScreenAsync(FraudScreeningRequest request, CancellationToken cancellationToken = default)
    {
        var profile = await _profiles.GetAsync(request.CustomerId, cancellationToken);
        var activity = await _activity.GetAsync(request.CustomerId, cancellationToken);

        var context = new FraudCheckContext(
            request.CustomerId,
            request.Amount,
            profile.IsVerified,
            activity.TodayTotal,
            activity.PaymentsInLastMinute,
            profile.IsBlocked);

        var result = _fraudChecks.Check(context);

        return new FraudScreeningResult(result.Passed, result.Reason);
    }
}