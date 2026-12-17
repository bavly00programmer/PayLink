using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Application.Payments;

public interface IPaymentReader
{
    Task<Payment?> FindByReferenceAsync(string reference, CancellationToken cancellationToken = default);
}
