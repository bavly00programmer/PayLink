using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Application.Payments;

public sealed class PaymentService(IPaymentRepository repository)
{
    public Task<Payment> InitiateAsync(InitiatePaymentCommand command, CancellationToken cancellationToken = default)
        => throw new NotImplementedException();
}
