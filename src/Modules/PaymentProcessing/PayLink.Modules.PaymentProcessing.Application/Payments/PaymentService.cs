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
        else if (await wallet.TryHoldAsync(payment.CustomerId, payment.Reference, payment.TotalAmount, cancellationToken))
        {
            payment.HoldFunds();
        }
        else
        {
            payment.Reject();
        }

        await repository.AddAsync(payment, cancellationToken);
        return payment;
    }
}