namespace PayLink.Modules.BillerIntegration.Application.Billers;

public enum BillerOutcome
{
    Success,
    Accepted,
    Refused,
    Timeout
}

public sealed record BillerResult(
    BillerOutcome Outcome,
    string? ErrorCode = null,
    string? Reason = null,
    string? BillerTransactionId = null);

public sealed record BillInquiryRequest(
    string BillerCode,
    string ServiceCode,
    IReadOnlyDictionary<string, string> CustomerInput);

public sealed record BillInquiryResult(
    BillerOutcome Outcome,
    decimal? BillAmount = null,
    string? ErrorCode = null,
    string? Reason = null,
    string? ExternalReference = null);

public sealed record BillerPayRequest(
    string PaymentReference,
    string BillerCode,
    string ServiceCode,
    decimal Amount,
    IReadOnlyDictionary<string, string> CustomerInput);

public interface IBillerAdapter
{
    string BillerCode { get; }

    Task<BillInquiryResult> InquireAsync(BillInquiryRequest request, CancellationToken cancellationToken = default);

    Task<BillerResult> PayAsync(BillerPayRequest request, CancellationToken cancellationToken = default);
}

public interface IBillerPaymentStatusReader
{
    string BillerCode { get; }

    Task<BillerResult> QueryStatusAsync(string paymentReference, CancellationToken cancellationToken = default);
}

public interface IBillerAdapterFactory
{
    IBillerAdapter Resolve(string billerCode);
}

public interface IPaymentResolutionGateway
{
    Task<bool> ResolveBillerOutcomeAsync(
        string paymentReference,
        BillerOutcome outcome,
        string? failureReason = null,
        CancellationToken cancellationToken = default);
}

public interface IBillerRetryScheduler
{
    Task ScheduleAsync(
        string paymentReference,
        string billerCode,
        IReadOnlyDictionary<string, string>? customerInput,
        CancellationToken cancellationToken = default);
}

public interface IBillerRetryCommand
{
    Task<BillerResult> ExecuteAsync(
        string billerCode,
        string paymentReference,
        CancellationToken cancellationToken = default);
}

public sealed class BillerAdapterNotFoundException(string billerCode)
    : InvalidOperationException($"No biller adapter registered for biller code '{billerCode}'.")
{
    public string BillerCode { get; } = billerCode;
}
