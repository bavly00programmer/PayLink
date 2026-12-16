using PayLink.Modules.FraudChecks.Application;
using PayLink.Modules.PaymentProcessing.Application.Payments;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Fraud;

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

    public Task<FraudScreeningResult> ScreenAsync(FraudScreeningRequest request, CancellationToken cancellationToken = default)
        => Task.FromResult(new FraudScreeningResult(true, null)); // skeleton: Red
}