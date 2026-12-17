using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using IntegrationOutcome = PayLink.Modules.BillerIntegration.Application.Billers.BillerOutcome;
using PaymentOutcome = PayLink.Modules.PaymentProcessing.Application.Payments.BillerOutcome;

namespace PayLink.Api.Integrations;

public sealed class PaymentResolutionGateway(PaymentService paymentService) : IPaymentResolutionGateway
{
    public Task<bool> ResolveBillerOutcomeAsync(
        string paymentReference,
        IntegrationOutcome outcome,
        string? failureReason = null,
        CancellationToken cancellationToken = default)
    {
        var mapped = outcome switch
        {
            IntegrationOutcome.Success => PaymentOutcome.Success,
            IntegrationOutcome.Refused => PaymentOutcome.Refused,
            _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Resolution outcome must be Success or Refused.")
        };

        return paymentService.ResolveBillerOutcomeAsync(paymentReference, mapped, failureReason, cancellationToken);
    }
}
