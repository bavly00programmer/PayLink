using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.FeesAndCommissions.Application.Contracts;

namespace PayLink.Modules.PaymentProcessing.Infrastructure;

// Temporary stand-ins until Accounts (wallet) and BillerIntegration modules provide the real adapters.
// They are registered with TryAdd, so a teammate's real registration replaces them.

public sealed class SimulatedWalletGateway : IWalletGateway
{
    private readonly object _gate = new();
    private readonly Dictionary<string, (string AgentId, decimal Amount)> _commissions = new(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, (string AgentId, decimal Amount)> CommissionCredits
    {
        get { lock (_gate) return new Dictionary<string, (string AgentId, decimal Amount)>(_commissions, StringComparer.Ordinal); }
    }

    public Task<bool> TryHoldAsync(string customerId, string paymentReference, decimal amount, CancellationToken cancellationToken = default)
        => Task.FromResult(true);

    public Task ReleaseAsync(string paymentReference, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task CaptureAsync(string paymentReference, CancellationToken cancellationToken = default)
        => Task.CompletedTask;

    public Task CreditAgentCommissionAsync(string agentId, string paymentReference, decimal amount, CancellationToken cancellationToken = default)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        lock (_gate)
        {
            if (_commissions.TryGetValue(paymentReference, out var existing))
            {
                if (existing.AgentId != agentId || existing.Amount != amount)
                    throw new InvalidOperationException("The payment reference was already credited with different commission details.");
                return Task.CompletedTask;
            }
            _commissions.Add(paymentReference, (agentId, amount));
        }
        return Task.CompletedTask;
    }
}

public sealed class WalletAgentCommissionCreditPort(IWalletGateway wallet) : IAgentCommissionCreditPort
{
    public Task CreditAsync(string agentId, string paymentReference, decimal amount, CancellationToken cancellationToken = default)
        => wallet.CreditAgentCommissionAsync(agentId, paymentReference, amount, cancellationToken);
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

public sealed class NoOpTemporaryAccountLock : ITemporaryAccountLock
{
    public Task LockAsync(string customerId, TimeSpan duration, CancellationToken cancellationToken = default)
        => Task.CompletedTask;
}
