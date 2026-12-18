namespace PayLink.Modules.PaymentProcessing.Application.Payments;

public sealed record FraudScreeningRequest(string CustomerId, decimal Amount);

public sealed record FraudScreeningResult(bool Passed, string? Reason);

public interface IFraudScreening
{
    Task<FraudScreeningResult> ScreenAsync(FraudScreeningRequest request, CancellationToken cancellationToken = default);
}

public interface IWalletGateway
{
    Task<bool> TryHoldAsync(string customerId, string paymentReference, decimal amount, CancellationToken cancellationToken = default);
    Task ReleaseAsync(string paymentReference, CancellationToken cancellationToken = default);
    Task CaptureAsync(string paymentReference, CancellationToken cancellationToken = default);
    Task CreditAgentCommissionAsync(string agentId, string paymentReference, decimal amount, CancellationToken cancellationToken = default);
    Task CreditRefundAsync(string customerId, string refundRequestId, decimal amount, CancellationToken cancellationToken = default)
        => Task.FromException(new NotSupportedException("Refund credits are not supported by this wallet adapter."));
}

public enum BillerOutcome
{
    Success,
    Accepted,
    Refused,
    Timeout
}

public sealed record BillerPaymentRequest(
    string PaymentReference,
    int BillerServiceId,
    decimal Amount,
    IReadOnlyDictionary<string, string>? CustomerInput = null);

public sealed record BillerPaymentResult(BillerOutcome Outcome, string? FailureReason = null);

public interface IBillerGateway
{
    Task<BillerOutcome> PayAsync(BillerPaymentRequest request, CancellationToken cancellationToken = default);

    async Task<BillerPaymentResult> PayWithResultAsync(BillerPaymentRequest request, CancellationToken cancellationToken = default)
        => new(await PayAsync(request, cancellationToken));
}
