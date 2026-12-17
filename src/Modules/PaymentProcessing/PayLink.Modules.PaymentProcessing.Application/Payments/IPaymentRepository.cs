using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Application.Payments;

public interface IPaymentRepository
{
    Task<Payment?> FindByIdempotencyKeyAsync(string customerId, string idempotencyKey, CancellationToken cancellationToken = default);

    Task<Payment?> FindByReferenceForUpdateAsync(string reference, CancellationToken cancellationToken = default);

    /// <summary>
    /// Must be atomic: throws <see cref="DuplicatePaymentException"/> when a payment with the same
    /// (CustomerId, IdempotencyKey) already exists.
    /// </summary>
    Task AddAsync(Payment payment, CancellationToken cancellationToken = default);

    Task UpdateAsync(Payment payment, CancellationToken cancellationToken = default);
}