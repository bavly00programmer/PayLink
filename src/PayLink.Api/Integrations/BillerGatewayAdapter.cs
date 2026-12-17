using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using IntegrationOutcome = PayLink.Modules.BillerIntegration.Application.Billers.BillerOutcome;
using PaymentOutcome = PayLink.Modules.PaymentProcessing.Application.Payments.BillerOutcome;

namespace PayLink.Api.Integrations;

public sealed class BillerGatewayAdapter(
    IBillerCatalogReader catalogReader,
    IBillerAdapterFactory adapterFactory,
    IBillerRetryScheduler? retryScheduler = null,
    IHttpContextAccessor? httpContextAccessor = null) : IBillerGateway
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

        BillerResult result;
        try
        {
            result = await resolution.Adapter!.PayAsync(
                new BillerPayRequest(
                    request.PaymentReference,
                    resolution.Service!.BillerCode,
                    resolution.Service.Code,
                    request.Amount,
                    resolution.Input),
                cancellationToken);
        }
        catch (OperationCanceledException) when (!IsCallerDisconnected())
        {
            result = new BillerResult(IntegrationOutcome.Timeout, "TIMEOUT", "Biller payment timed out.");
        }

        if (result.Outcome == IntegrationOutcome.Timeout && retryScheduler is not null)
        {
            await retryScheduler.ScheduleAsync(
                request.PaymentReference,
                resolution.Service!.BillerCode,
                resolution.Input,
                CancellationToken.None);
        }

        return new BillerPaymentResult(MapOutcome(result.Outcome), result.Reason ?? result.ErrorCode);
    }

    private bool IsCallerDisconnected() =>
        httpContextAccessor?.HttpContext?.RequestAborted.IsCancellationRequested == true;

    private static PaymentOutcome MapOutcome(IntegrationOutcome outcome) => outcome switch
    {
        IntegrationOutcome.Success => PaymentOutcome.Success,
        IntegrationOutcome.Accepted => PaymentOutcome.Accepted,
        IntegrationOutcome.Refused => PaymentOutcome.Refused,
        IntegrationOutcome.Timeout => PaymentOutcome.Timeout,
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unsupported biller outcome.")
    };
}
