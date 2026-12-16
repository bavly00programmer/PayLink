using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Application.Payments;

public sealed class PaymentService(
    IPaymentRepository repository,
    IFraudScreening fraudScreening,
    IWalletGateway wallet,
    IBillerGateway biller)
{
    public async Task<Payment> InitiateAsync(InitiatePaymentCommand command, CancellationToken cancellationToken = default)
    {
        var existing = await repository.FindByIdempotencyKeyAsync(
            command.CustomerId, command.IdempotencyKey, cancellationToken);
        if (existing is not null)
            return existing;

        var payment = Payment.Create(
            command.CustomerId,
            command.IdempotencyKey,
            command.BillerServiceId,
            command.BillAmount,
            command.FeeAmount);

        var screening = await fraudScreening.ScreenAsync(
            new FraudScreeningRequest(payment.CustomerId, payment.BillAmount), cancellationToken);

        if (!screening.Passed)
        {
            payment.Reject();
        }
        else if (!await wallet.TryHoldAsync(payment.CustomerId, payment.Reference, payment.TotalAmount, cancellationToken))
        {
            payment.Reject();
        }
        else
        {
            payment.HoldFunds();
            await SubmitToBillerAsync(payment, cancellationToken);
        }

        await repository.AddAsync(payment, cancellationToken);
        return payment;
    }

    private async Task SubmitToBillerAsync(Payment payment, CancellationToken cancellationToken)
    {
        payment.SendToBiller();

        var outcome = await biller.PayAsync(
            new BillerPaymentRequest(payment.Reference, payment.BillerServiceId, payment.BillAmount),
            cancellationToken);

        switch (outcome)
        {
            case BillerOutcome.Success:
                payment.Complete();
                await wallet.CaptureAsync(payment.Reference, cancellationToken);
                break;

            case BillerOutcome.Refused:
                payment.Fail();
                await wallet.ReleaseAsync(payment.Reference, cancellationToken);
                payment.Refund();
                break;

            case BillerOutcome.Timeout:
                // The biller may have received the payment: keep the hold and never refund automatically.
                payment.MarkUnknown();
                break;

            default:
                throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown biller outcome");
        }
    }
}