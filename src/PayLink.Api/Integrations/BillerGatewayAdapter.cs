using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Domain.Billers;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using IntegrationOutcome = PayLink.Modules.BillerIntegration.Application.Billers.BillerOutcome;
using PaymentOutcome = PayLink.Modules.PaymentProcessing.Application.Payments.BillerOutcome;

namespace PayLink.Api.Integrations;

public sealed class BillerGatewayAdapter(
    IBillerCatalogReader catalogReader,
    IBillerAdapterFactory adapterFactory) : IBillerGateway
{
    private static readonly IReadOnlyDictionary<string, string> EmptyInput =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public async Task<PaymentOutcome> PayAsync(BillerPaymentRequest request, CancellationToken cancellationToken = default)
        => (await PayWithResultAsync(request, cancellationToken)).Outcome;

    public async Task<BillerPaymentResult> PayWithResultAsync(BillerPaymentRequest request, CancellationToken cancellationToken = default)
    {
        var service = await catalogReader.GetServiceByIdAsync(request.BillerServiceId, cancellationToken);
        if (service is null || !service.IsActive || !service.BillerIsActive)
        {
            return new BillerPaymentResult(PaymentOutcome.Refused, "Biller service is unavailable or inactive.");
        }

        if (service.IntegrationMode == BillerIntegrationMode.Batch)
        {
            return new BillerPaymentResult(
                PaymentOutcome.Refused,
                $"Biller service '{service.Code}' uses Batch mode and does not support live payment.");
        }

        var input = request.CustomerInput ?? EmptyInput;
        var missingField = FindMissingRequiredField(service.RequiredInputFields, input);
        if (missingField is not null)
        {
            return new BillerPaymentResult(
                PaymentOutcome.Refused,
                $"Missing required customer input '{missingField}'.");
        }

        IBillerAdapter adapter;
        try
        {
            adapter = adapterFactory.Resolve(service.BillerCode);
        }
        catch (BillerAdapterNotFoundException)
        {
            return new BillerPaymentResult(
                PaymentOutcome.Refused,
                $"No live adapter configured for biller '{service.BillerCode}'.");
        }

        var result = await adapter.PayAsync(
            new BillerPayRequest(request.PaymentReference, service.BillerCode, service.Code, request.Amount, input),
            cancellationToken);

        return new BillerPaymentResult(MapOutcome(result.Outcome), result.Reason ?? result.ErrorCode);
    }

    private static string? FindMissingRequiredField(
        IReadOnlyList<RequiredInputFieldDto> requiredFields,
        IReadOnlyDictionary<string, string> input)
    {
        foreach (var field in requiredFields)
        {
            if (!field.IsRequired) continue;

            var hasValue = input.Any(kvp =>
                string.Equals(kvp.Key, field.FieldName, StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(kvp.Value));

            if (!hasValue) return field.FieldName;
        }

        return null;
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
