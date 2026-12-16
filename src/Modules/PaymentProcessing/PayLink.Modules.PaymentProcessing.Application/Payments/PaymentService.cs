using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Application.Payments;

public sealed class PaymentService(
    IPaymentRepository repository,
    IFraudScreening fraudScreening,
    IWalletGateway wallet)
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

        await repository.AddAsync(payment, cancellationToken);
        return payment;
    }
}