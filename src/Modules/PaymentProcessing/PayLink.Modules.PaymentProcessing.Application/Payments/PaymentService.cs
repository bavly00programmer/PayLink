using PayLink.BuildingBlocks.Contracts;
using PayLink.Modules.FeesAndCommissions.Application.Contracts;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Application.Payments;

public sealed class PaymentService(
    IPaymentRepository repository,
    IFraudScreening fraudScreening,
    IWalletGateway wallet,
    IBillerGateway biller,
    PaymentOptions? options = null,
    IFeesAndCommissionsService? feesAndCommissions = null,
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
        {
            await ProcessCommissionIfRequiredAsync(existing, ct);
            return existing;
        }

        var payment = Payment.Create(
            command.CustomerId,
            command.IdempotencyKey,
            command.BillerServiceId,
            command.BillAmount,
            command.FeeAmount,
            command.AgentId,
            command.PromotionApplied,
            _timeProvider.GetUtcNow());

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

            await ProcessCommissionIfRequiredAsync(winner, ct);
            return winner;
        }

        var screening = await fraudScreening.ScreenAsync(new FraudScreeningRequest(payment.CustomerId, payment.BillAmount), ct);

        string? failureReason = null;
        if (!screening.Passed)
        {
            payment.Reject();
            payment.SetFailureReason(screening.Reason);
        }
        else if (!await wallet.TryHoldAsync(payment.CustomerId, payment.Reference, payment.TotalAmount, ct))
        {
            payment.Reject();
            payment.SetFailureReason("Insufficient wallet balance.");
        }
        else
        {
            payment.HoldFunds();
            failureReason = await SubmitToBillerAsync(payment, command.CustomerInput, ct);
        }

        await repository.UpdateAsync(payment, ct);
        await ProcessCommissionIfRequiredAsync(payment, ct);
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
        {
            payment.Fail();
            payment.SetFailureReason(failureReason);
        }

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

        await ProcessCommissionIfRequiredAsync(payment, ct);
        await PublishTerminalEventAsync(payment, failureReason, ct);
        return true;
    }

    private async Task ProcessCommissionIfRequiredAsync(Payment payment, CancellationToken ct)
    {
        if (feesAndCommissions is null || payment.AgentId is null)
            return;

        var outcome = payment.Status switch
        {
            PaymentStatus.Completed => CommissionPaymentOutcome.Completed,
            PaymentStatus.Failed => CommissionPaymentOutcome.Failed,
            PaymentStatus.Rejected => CommissionPaymentOutcome.Rejected,
            PaymentStatus.Unknown => CommissionPaymentOutcome.Unknown,
            _ => (CommissionPaymentOutcome?)null
        };

        if (outcome is null) return;
        await feesAndCommissions.ProcessAgentCommissionAsync(
            new AgentCommissionRequest(payment.AgentId, payment.Reference, payment.FeeAmount, outcome.Value, payment.PromotionApplied), ct);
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
                // Async biller acceptance: keep funds held until callback resolution.
                return null;

            case BillerOutcome.Refused:
                var refusedReason = string.IsNullOrWhiteSpace(result.FailureReason) ? DefaultFailureReason : result.FailureReason;
                payment.Fail();
                payment.SetFailureReason(refusedReason);
                await wallet.ReleaseAsync(payment.Reference, ct);
                return refusedReason;

            case BillerOutcome.Timeout:
                payment.MarkUnknown(); // keep the hold; the resolution path handles later confirmation
                payment.SetFailureReason("Biller timeout; outcome is unknown.");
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

        ct.ThrowIfCancellationRequested();

        cts.Cancel();
        _ = call.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        return new BillerPaymentResult(BillerOutcome.Timeout);
    }
}
