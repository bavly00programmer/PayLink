using PayLink.Modules.PaymentProcessing.Application.Payments;

namespace PayLink.Modules.PaymentProcessing.Infrastructure;

// Temporary stand-ins until Accounts (wallet) and BillerIntegration modules provide the real adapters.
// They are registered with TryAdd, so a teammate's real registration replaces them.

public sealed class SimulatedWalletGateway : IWalletGateway
{
    public Task<bool> TryHoldAsync(string customerId, string paymentReference, decimal amount, CancellationToken cancellationToken = default)
        => Task.FromResult(true);

    public Task ReleaseAsync(string paymentReference, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task CaptureAsync(string paymentReference, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}

public sealed class SimulatedBillerGateway : IBillerGateway
{
    // Demo hooks: amount 13 => biller refuses, amount 99 => biller times out, anything else succeeds.
    public Task<BillerOutcome> PayAsync(BillerPaymentRequest request, CancellationToken cancellationToken = default)
        => Task.FromResult(request.Amount switch
        {
            13m => BillerOutcome.Refused,
            99m => BillerOutcome.Timeout,
            _ => BillerOutcome.Success
        });
}

public sealed class SimulatedRiskProfileProvider : ICustomerRiskProfileProvider
{
    public Task<CustomerRiskProfile> GetAsync(string customerId, CancellationToken cancellationToken = default)
        => Task.FromResult(new CustomerRiskProfile(IsVerified: false, IsBlocked: false));
}