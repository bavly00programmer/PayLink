using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using IntegrationOutcome = PayLink.Modules.BillerIntegration.Application.Billers.BillerOutcome;
using PaymentOutcome = PayLink.Modules.PaymentProcessing.Application.Payments.BillerOutcome;

namespace PayLink.Api.Integrations;

public sealed class BillerGatewayAdapter(
    IBillerCatalogReader catalogReader,
    IBillerAdapterFactory adapterFactory) : IBillerGateway
{
    public async Task<PaymentOutcome> PayAsync(BillerPaymentRequest request, CancellationToken cancellationToken = default)
        => (await PayWithResultAsync(request, cancellationToken)).Outcome;

    public async Task<BillerPaymentResult> PayWithResultAsync(BillerPaymentRequest request, CancellationToken cancellationToken = default)
    {
        var resolution = await LiveBillerServiceResolver.ResolveAsync(
            catalogReader,
            adapterFactory,
            request.BillerServiceId,
            request.CustomerInput,
            cancellationToken);

        if (!resolution.IsSuccess)
        {
            return new BillerPaymentResult(PaymentOutcome.Refused, resolution.ErrorMessage);
        }

        var result = await resolution.Adapter!.PayAsync(
            new BillerPayRequest(
                request.PaymentReference,
                resolution.Service!.BillerCode,
                resolution.Service.Code,
                request.Amount,
                resolution.Input),
            cancellationToken);

        return new BillerPaymentResult(MapOutcome(result.Outcome), result.Reason ?? result.ErrorCode);
    }

    private static PaymentOutcome MapOutcome(IntegrationOutcome outcome) => outcome switch
    {
        IntegrationOutcome.Success => PaymentOutcome.Success,
        IntegrationOutcome.Accepted => PaymentOutcome.Accepted,
        IntegrationOutcome.Refused => PaymentOutcome.Refused,
        IntegrationOutcome.Timeout => PaymentOutcome.Timeout,
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unsupported biller outcome.")
    };
}
