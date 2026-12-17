using PayLink.Modules.BillerIntegration.Application.Billers;

namespace PayLink.Modules.BillerIntegration.Infrastructure.Retries;

public sealed class QueryBillerStatusCommand : IBillerRetryCommand
{
    private readonly Dictionary<string, IBillerPaymentStatusReader> _readers;

    public QueryBillerStatusCommand(IEnumerable<IBillerPaymentStatusReader> readers)
    {
        ArgumentNullException.ThrowIfNull(readers);

        _readers = new Dictionary<string, IBillerPaymentStatusReader>(StringComparer.OrdinalIgnoreCase);
        foreach (var reader in readers)
        {
            if (!string.IsNullOrWhiteSpace(reader.BillerCode))
            {
                _readers[reader.BillerCode.Trim()] = reader;
            }
        }
    }

    public Task<BillerResult> ExecuteAsync(
        string billerCode,
        string paymentReference,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(billerCode) || !_readers.TryGetValue(billerCode.Trim(), out var reader))
        {
            return Task.FromResult(new BillerResult(
                BillerOutcome.Timeout,
                ErrorCode: "STATUS_QUERY_UNSUPPORTED",
                Reason: $"No status reader registered for biller '{billerCode}'."));
        }

        return reader.QueryStatusAsync(paymentReference, cancellationToken);
    }
}
