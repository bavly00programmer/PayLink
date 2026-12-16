using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Tests.PaymentProcessing;

internal sealed class InMemoryPaymentRepository : IPaymentRepository
{
    public List<Payment> Items { get; } = new();

    public Task<Payment?> FindByIdempotencyKeyAsync(string customerId, string idempotencyKey, CancellationToken cancellationToken = default)
        => Task.FromResult(Items.FirstOrDefault(p => p.CustomerId == customerId && p.IdempotencyKey == idempotencyKey));

    public Task AddAsync(Payment payment, CancellationToken cancellationToken = default)
    {
        Items.Add(payment);
        return Task.CompletedTask;
    }
}

internal sealed class FakeFraudScreening(bool passes = true) : IFraudScreening
{
    public int Calls { get; private set; }

    public Task<FraudScreeningResult> ScreenAsync(FraudScreeningRequest request, CancellationToken cancellationToken = default)
    {
        Calls++;
        return Task.FromResult(new FraudScreeningResult(passes, passes ? null : "Blocked by fraud rules"));
    }
}

internal sealed class FakeWalletGateway(bool canHold = true) : IWalletGateway
{
    public List<(string CustomerId, string Reference, decimal Amount)> Holds { get; } = new();
    public List<string> Released { get; } = new();
    public List<string> Captured { get; } = new();

    public Task<bool> TryHoldAsync(string customerId, string paymentReference, decimal amount, CancellationToken cancellationToken = default)
    {
        if (!canHold)
            return Task.FromResult(false);

        Holds.Add((customerId, paymentReference, amount));
        return Task.FromResult(true);
    }

    public Task ReleaseAsync(string paymentReference, CancellationToken cancellationToken = default)
    {
        Released.Add(paymentReference);
        return Task.CompletedTask;
    }

    public Task CaptureAsync(string paymentReference, CancellationToken cancellationToken = default)
    {
        Captured.Add(paymentReference);
        return Task.CompletedTask;
    }
}


internal sealed class FakeBillerGateway(BillerOutcome outcome = BillerOutcome.Success) : IBillerGateway
{
    public List<BillerPaymentRequest> Requests { get; } = new();

    public Task<BillerOutcome> PayAsync(BillerPaymentRequest request, CancellationToken cancellationToken = default)
    {
        Requests.Add(request);
        return Task.FromResult(outcome);
    }
}

internal static class TestServices
{
    public static PaymentService Create(
        InMemoryPaymentRepository? repo = null,
        FakeFraudScreening? fraud = null,
        FakeWalletGateway? wallet = null,
        FakeBillerGateway? biller = null)
        => new(
            repo ?? new InMemoryPaymentRepository(),
            fraud ?? new FakeFraudScreening(),
            wallet ?? new FakeWalletGateway(),
            biller ?? new FakeBillerGateway());
}