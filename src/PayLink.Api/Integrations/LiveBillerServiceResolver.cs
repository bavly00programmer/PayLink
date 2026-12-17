using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Domain.Billers;
using PayLink.Modules.BillerIntegration.Application.Billers;

namespace PayLink.Api.Integrations;

internal enum LiveBillerFailureKind
{
    NotFound,
    Disabled,
    BatchMode,
    MissingInput,
    AdapterUnavailable
}

internal sealed record LiveBillerResolution(
    BillerServiceDetails? Service,
    IBillerAdapter? Adapter,
    IReadOnlyDictionary<string, string> Input,
    LiveBillerFailureKind? FailureKind,
    string? ErrorMessage)
{
    public bool IsSuccess => FailureKind is null && Service is not null && Adapter is not null;
}

internal static class LiveBillerServiceResolver
{
    private static readonly IReadOnlyDictionary<string, string> Empty =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

    public static async Task<LiveBillerResolution> ResolveAsync(
        IBillerCatalogReader catalogReader,
        IBillerAdapterFactory? adapterFactory,
        int billerServiceId,
        IReadOnlyDictionary<string, string>? customerInput,
        CancellationToken cancellationToken)
    {
        var service = await catalogReader.GetServiceByIdAsync(billerServiceId, cancellationToken);
        if (service is null)
        {
            return Failure(LiveBillerFailureKind.NotFound, $"Biller service '{billerServiceId}' was not found.");
        }

        if (!service.IsActive || !service.BillerIsActive)
        {
            return Failure(LiveBillerFailureKind.Disabled, $"Biller service '{service.Code}' is disabled.");
        }

        if (service.IntegrationMode == BillerIntegrationMode.Batch)
        {
            return Failure(
                LiveBillerFailureKind.BatchMode,
                $"Biller service '{service.Code}' uses Batch mode and does not support live operations.");
        }

        var input = customerInput ?? Empty;
        var missingField = FindMissingRequiredField(service.RequiredInputFields, input);
        if (missingField is not null)
        {
            return Failure(LiveBillerFailureKind.MissingInput, $"Missing required customer input '{missingField}'.");
        }

        if (adapterFactory is null)
        {
            return Failure(LiveBillerFailureKind.AdapterUnavailable, "Live biller adapters are disabled.");
        }

        try
        {
            var adapter = adapterFactory.Resolve(service.BillerCode);
            return new LiveBillerResolution(service, adapter, input, null, null);
        }
        catch (BillerAdapterNotFoundException ex)
        {
            return Failure(LiveBillerFailureKind.AdapterUnavailable, ex.Message);
        }
    }

    private static LiveBillerResolution Failure(LiveBillerFailureKind kind, string message)
        => new(null, null, Empty, kind, message);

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
}
