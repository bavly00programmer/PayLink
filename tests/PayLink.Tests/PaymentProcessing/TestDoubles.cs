using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Tests.PaymentProcessing;

internal sealed class InMemoryPaymentRepository : IPaymentRepository
{
    private readonly object _gate = new();
    private readonly List<Payment> _items = new();

    public IReadOnlyList<Payment> Items
    {
        get { lock (_gate) return _items.ToList(); }
    }

    public Task<Payment?> FindByIdempotencyKeyAsync(string customerId, string idempotencyKey, CancellationToken cancellationToken = default)
    {
        lock (_gate)
            return Task.FromResult(_items.FirstOrDefault(p => p.CustomerId == customerId && p.IdempotencyKey == idempotencyKey));
    }

    public Task AddAsync(Payment payment, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (_items.Any(p => p.CustomerId == payment.CustomerId && p.IdempotencyKey == payment.IdempotencyKey))
                throw new DuplicatePaymentException(payment.CustomerId, payment.IdempotencyKey);

            _items.Add(payment);
        }

        return Task.CompletedTask;
    }

    public Task UpdateAsync(Payment payment, CancellationToken cancellationToken = default)
        => Task.CompletedTask; // the same instance is already stored in memory
}

internal sealed class FakeFraudScreening(bool passes = true) : IFraudScreening
{
    private int _calls;

    public int Calls => _calls;

    public Task<FraudScreeningResult> ScreenAsync(FraudScreeningRequest request, CancellationToken cancellationToken = default)
    {
        Interlocked.Increment(ref _calls);
        return Task.FromResult(new FraudScreeningResult(passes, passes ? null : "Blocked by fraud rules"));
    }
}

internal sealed class FakeWalletGateway(bool canHold = true, decimal? balance = null) : IWalletGateway
{
    private readonly object _gate = new();
    private readonly List<(string CustomerId, string Reference, decimal Amount)> _holds = new();
    private readonly List<string> _released = new();
    private readonly List<string> _captured = new();
    private decimal _available = balance ?? decimal.MaxValue;

    public IReadOnlyList<(string CustomerId, string Reference, decimal Amount)> Holds
    {
        get { lock (_gate) return _holds.ToList(); }
    }

    public IReadOnlyList<string> Released
    {
        get { lock (_gate) return _released.ToList(); }
    }

    public IReadOnlyList<string> Captured
    {
        get { lock (_gate) return _captured.ToList(); }
    }

    public decimal Available
    {
        get { lock (_gate) return _available; }
    }

    public Task<bool> TryHoldAsync(string customerId, string paymentReference, decimal amount, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            if (!canHold || amount > _available)
                return Task.FromResult(false);

            _available -= amount;
            _holds.Add((customerId, paymentReference, amount));
            return Task.FromResult(true);
        }
    }

    public Task ReleaseAsync(string paymentReference, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var hold = _holds.FirstOrDefault(h => h.Reference == paymentReference);
            if (hold.Reference is not null)
                _available += hold.Amount;

            _released.Add(paymentReference);
        }

        return Task.CompletedTask;
    }

    public Task CreditAgentCommissionAsync(string agentId, string paymentReference, decimal amount, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(agentId)) throw new ArgumentException("Agent ID is required.", nameof(agentId));
        if (string.IsNullOrWhiteSpace(paymentReference)) throw new ArgumentException("Payment reference is required.", nameof(paymentReference));
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount));
        return Task.CompletedTask;
    }
    public Task CaptureAsync(string paymentReference, CancellationToken cancellationToken = default)
    {
        lock (_gate)
            _captured.Add(paymentReference);

        return Task.CompletedTask;
    }
}

internal sealed class FakeBillerGateway(BillerOutcome outcome = BillerOutcome.Success, int delayMs = 0) : IBillerGateway
{
    private readonly object _gate = new();
    private readonly List<BillerPaymentRequest> _requests = new();

    public IReadOnlyList<BillerPaymentRequest> Requests
    {
        get { lock (_gate) return _requests.ToList(); }
    }

    public async Task<BillerOutcome> PayAsync(BillerPaymentRequest request, CancellationToken cancellationToken = default)
    {
        lock (_gate)
            _requests.Add(request);

        if (delayMs > 0)
            await Task.Delay(delayMs, cancellationToken);

        return outcome;
    }
}

internal static class TestServices
{
    public static PaymentService Create(
        InMemoryPaymentRepository? repo = null,
        FakeFraudScreening? fraud = null,
        FakeWalletGateway? wallet = null,
        FakeBillerGateway? biller = null,
        PaymentOptions? options = null)
        => new(
            repo ?? new InMemoryPaymentRepository(),
            fraud ?? new FakeFraudScreening(),
            wallet ?? new FakeWalletGateway(),
            biller ?? new FakeBillerGateway(),
            options);
}