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
}
