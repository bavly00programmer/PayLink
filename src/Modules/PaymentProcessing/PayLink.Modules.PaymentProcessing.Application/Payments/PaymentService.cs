using PayLink.BuildingBlocks.Contracts;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Application.Payments;

public sealed class PaymentService(
    IPaymentRepository repository,
    IFraudScreening fraudScreening,
    IWalletGateway wallet,
    IBillerGateway biller,
    PaymentOptions? options = null,
    IIntegrationEventPublisher? eventPublisher = null,
    TimeProvider? timeProvider = null)
{
    private const string DefaultFailureReason = "Biller refused payment.";
    private readonly PaymentOptions _options = options ?? new PaymentOptions();
    private readonly TimeProvider _timeProvider = timeProvider ?? TimeProvider.System;

    public async Task<Payment> InitiateAsync(InitiatePaymentCommand command, CancellationToken ct = default)
    {
        var existing = await repository.FindByIdempotencyKeyAsync(command.CustomerId, command.IdempotencyKey, ct);
        if (existing is not null)
            return existing;

        var payment = Payment.Create(
            command.CustomerId,
            command.IdempotencyKey,
            command.BillerServiceId,
            command.BillAmount,
            command.FeeAmount);

        // Reserve the idempotency key BEFORE any side effect.
        // The repository enforces uniqueness atomically, so only one concurrent request wins.
        try
        {
            await repository.AddAsync(payment, ct);
        }
        catch (DuplicatePaymentException)
        {
            var winner = await repository.FindByIdempotencyKeyAsync(command.CustomerId, command.IdempotencyKey, ct);
            if (winner is null)
                throw;

            return winner;
        }

        var screening = await fraudScreening.ScreenAsync(new FraudScreeningRequest(payment.CustomerId, payment.BillAmount), ct);

        string? failureReason = null;
        if (!screening.Passed)
        {
            payment.Reject();
        }
        else if (!await wallet.TryHoldAsync(payment.CustomerId, payment.Reference, payment.TotalAmount, ct))
        {
            payment.Reject();
        }
        else
        {
            payment.HoldFunds();
            failureReason = await SubmitToBillerAsync(payment, command.CustomerInput, ct);
        }

        await repository.UpdateAsync(payment, ct);
        await PublishTerminalEventAsync(payment, failureReason, ct);
        return payment;
    }

    public async Task<bool> ResolveBillerOutcomeAsync(
        string reference,
        BillerOutcome outcome,
        string? failureReason = null,
        CancellationToken ct = default)
    {
        if (outcome is not (BillerOutcome.Success or BillerOutcome.Refused))
            throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Resolution outcome must be Success or Refused.");

        var payment = await repository.FindByReferenceForUpdateAsync(reference, ct);
        if (payment is null || payment.Status is not (PaymentStatus.SentToBiller or PaymentStatus.Unknown))
            return false;

        if (outcome == BillerOutcome.Success)
            payment.Complete();
        else
            payment.Fail();

        try
        {
            await repository.UpdateAsync(payment, ct);
        }
        catch (ConcurrentPaymentUpdateException)
        {
            // Hard case #6: simultaneous resolution lost the concurrency race; treat as idempotent no-op.
            return false;
        }

        if (outcome == BillerOutcome.Success)
            await wallet.CaptureAsync(payment.Reference, ct);
        else
            await wallet.ReleaseAsync(payment.Reference, ct);

        await PublishTerminalEventAsync(payment, failureReason, ct);
        return true;
    }

    private async Task<string?> SubmitToBillerAsync(Payment payment, IReadOnlyDictionary<string, string>? customerInput, CancellationToken ct)
    {
        payment.SendToBiller();

        var result = await CallBillerWithTimeoutAsync(payment, customerInput, ct);

        switch (result.Outcome)
        {
            case BillerOutcome.Success:
                payment.Complete();
                await wallet.CaptureAsync(payment.Reference, ct);
                return null;

            case BillerOutcome.Accepted:
                // Async biller acceptance (e.g. TopUpNet): stay SentToBiller with funds held until callback.
                return null;

            case BillerOutcome.Refused:
                // Hard case #3: the payment becomes Failed and the hold is released.
                payment.Fail();
                await wallet.ReleaseAsync(payment.Reference, ct);
                return result.FailureReason;

            case BillerOutcome.Timeout:
                payment.MarkUnknown(); // keep the hold, never auto-refund
                return null;

            default:
                throw new ArgumentOutOfRangeException(nameof(result.Outcome), result.Outcome, "Unknown biller outcome");
        }
    }

    private async Task PublishTerminalEventAsync(Payment payment, string? failureReason, CancellationToken ct)
    {
        if (eventPublisher is null)
            return;

        var occurredAt = _timeProvider.GetUtcNow();
        if (payment.Status == PaymentStatus.Completed)
        {
            await eventPublisher.PublishAsync(
                new PaymentCompletedIntegrationEvent(
                    payment.Reference,
                    payment.CustomerId,
                    payment.BillerServiceId,
                    payment.BillAmount,
                    payment.FeeAmount,
                    payment.TotalAmount,
                    occurredAt),
                ct);
        }
        else if (payment.Status == PaymentStatus.Failed)
        {
            await eventPublisher.PublishAsync(
                new PaymentFailedIntegrationEvent(
                    payment.Reference,
                    payment.CustomerId,
                    payment.BillerServiceId,
                    payment.BillAmount,
                    payment.FeeAmount,
                    payment.TotalAmount,
                    string.IsNullOrWhiteSpace(failureReason) ? DefaultFailureReason : failureReason,
                    occurredAt),
                ct);
        }
    }

    private async Task<BillerPaymentResult> CallBillerWithTimeoutAsync(
        Payment payment,
        IReadOnlyDictionary<string, string>? customerInput,
        CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);

        var call = biller.PayWithResultAsync(
            new BillerPaymentRequest(payment.Reference, payment.BillerServiceId, payment.BillAmount, customerInput),
            cts.Token);

        var finished = await Task.WhenAny(call, Task.Delay(_options.BillerTimeout, ct));
        if (finished == call)
            return await call;

        // Either the caller cancelled, or the biller took longer than the allowed time.
        ct.ThrowIfCancellationRequested();

        cts.Cancel();
        _ = call.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        return new BillerPaymentResult(BillerOutcome.Timeout);
    }
}