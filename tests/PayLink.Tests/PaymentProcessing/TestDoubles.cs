using PayLink.BuildingBlocks.Contracts;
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

    public Task<Payment?> FindByReferenceForUpdateAsync(string reference, CancellationToken cancellationToken = default)
    {
        lock (_gate)
        {
            var found = _items.FirstOrDefault(p => p.Reference == reference);
            return Task.FromResult(found is null
                ? null
                : Payment.Restore(
                    found.Reference,
                    found.CustomerId,
                    found.IdempotencyKey,
                    found.BillerServiceId,
                    found.BillAmount,
                    found.FeeAmount,
                    found.Status,
                    found.History.ToList()));
        }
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
    {
        lock (_gate)
        {
            var idx = _items.FindIndex(p => p.Reference == payment.Reference);
            if (idx >= 0 && !ReferenceEquals(_items[idx], payment))
            {
                var current = _items[idx];
                var expectedPreviousStatus = payment.History.Count >= 2 ? payment.History[^2].Status : current.Status;
                if (current.Status != expectedPreviousStatus)
                    throw new ConcurrentPaymentUpdateException(payment.Reference);

                _items[idx] = payment;
            }
        }

        return Task.CompletedTask;
    }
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

internal sealed class FakeBillerGateway(
    BillerOutcome outcome = BillerOutcome.Success,
    int delayMs = 0,
    string? failureReason = null) : IBillerGateway
{
    private readonly object _gate = new();
    private readonly List<BillerPaymentRequest> _requests = new();

    public IReadOnlyList<BillerPaymentRequest> Requests
    {
        get { lock (_gate) return _requests.ToList(); }
    }

    public async Task<BillerOutcome> PayAsync(BillerPaymentRequest request, CancellationToken cancellationToken = default)
        => (await PayWithResultAsync(request, cancellationToken)).Outcome;

    public async Task<BillerPaymentResult> PayWithResultAsync(BillerPaymentRequest request, CancellationToken cancellationToken = default)
    {
        lock (_gate)
            _requests.Add(request);

        if (delayMs > 0)
            await Task.Delay(delayMs, cancellationToken);

        return new BillerPaymentResult(outcome, failureReason);
    }
}

internal sealed class FakeIntegrationEventPublisher : IIntegrationEventPublisher
{
    private readonly object _gate = new();
    private readonly List<IIntegrationEvent> _published = new();

    public IReadOnlyList<IIntegrationEvent> Published
    {
        get { lock (_gate) return _published.ToList(); }
    }

    public ValueTask PublishAsync<T>(T message, CancellationToken cancellationToken = default) where T : IIntegrationEvent
    {
        lock (_gate)
            _published.Add(message);

        return ValueTask.CompletedTask;
    }
}

internal static class TestServices
{
    public static PaymentService Create(
        InMemoryPaymentRepository? repo = null,
        FakeFraudScreening? fraud = null,
        FakeWalletGateway? wallet = null,
        FakeBillerGateway? biller = null,
        PaymentOptions? options = null,
        IIntegrationEventPublisher? eventPublisher = null)
        => new(
            repo ?? new InMemoryPaymentRepository(),
            fraud ?? new FakeFraudScreening(),
            wallet ?? new FakeWalletGateway(),
            biller ?? new FakeBillerGateway(),
            options,
            eventPublisher: eventPublisher);
}