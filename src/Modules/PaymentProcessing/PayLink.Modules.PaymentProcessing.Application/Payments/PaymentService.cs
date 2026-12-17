using PayLink.Modules.PaymentProcessing.Domain.Payments;
using PayLink.Modules.FeesAndCommissions.Application.Contracts;

namespace PayLink.Modules.PaymentProcessing.Application.Payments;

public sealed class PaymentService(
    IPaymentRepository repository,
    IFraudScreening fraudScreening,
    IWalletGateway wallet,
    IBillerGateway biller,
    PaymentOptions? options = null,
    IFeesAndCommissionsService? feesAndCommissions = null)
{
    private readonly PaymentOptions _options = options ?? new PaymentOptions();

    public async Task<Payment> InitiateAsync(InitiatePaymentCommand command, CancellationToken ct = default)
    {
        var existing = await repository.FindByIdempotencyKeyAsync(command.CustomerId, command.IdempotencyKey, ct);
        if (existing is not null)
        {
            await ProcessCommissionIfRequiredAsync(existing, ct);
            return existing;
        }

        var quote = feesAndCommissions is null
            ? null
            : await feesAndCommissions.CalculateFeeAsync(
                new FeeCalculationRequest(command.BillerServiceId, command.Category, command.BillAmount), ct);

        var payment = Payment.Create(
            command.CustomerId,
            command.IdempotencyKey,
            command.BillerServiceId,
            command.BillAmount,
            quote?.ServiceFee ?? command.FeeAmount,
            command.AgentId,
            quote?.PromotionApplied ?? false);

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
            await SubmitToBillerAsync(payment, ct);
        }

        await repository.UpdateAsync(payment, ct);
        await ProcessCommissionIfRequiredAsync(payment, ct);
        return payment;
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

    private async Task SubmitToBillerAsync(Payment payment, CancellationToken ct)
    {
        payment.SendToBiller();

        var outcome = await CallBillerWithTimeoutAsync(payment, ct);

        switch (outcome)
        {
            case BillerOutcome.Success:
                payment.Complete();
                await wallet.CaptureAsync(payment.Reference, ct);
                break;

            case BillerOutcome.Refused:
                // Hard case #3: the payment becomes Failed and the hold is released.
                payment.Fail();
                await wallet.ReleaseAsync(payment.Reference, ct);
                break;

            case BillerOutcome.Timeout:
                payment.MarkUnknown(); // keep the hold, never auto-refund
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown biller outcome");
        }
    }

    private async Task<BillerOutcome> CallBillerWithTimeoutAsync(Payment payment, CancellationToken ct)
    {
        using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);

        var call = biller.PayAsync(
            new BillerPaymentRequest(payment.Reference, payment.BillerServiceId, payment.BillAmount),
            cts.Token);

        var finished = await Task.WhenAny(call, Task.Delay(_options.BillerTimeout, ct));
        if (finished == call)
            return await call;

        // Either the caller cancelled, or the biller took longer than the allowed time.
        ct.ThrowIfCancellationRequested();

        cts.Cancel();
        _ = call.ContinueWith(t => _ = t.Exception, TaskContinuationOptions.OnlyOnFaulted);
        return BillerOutcome.Timeout;
    }
}
