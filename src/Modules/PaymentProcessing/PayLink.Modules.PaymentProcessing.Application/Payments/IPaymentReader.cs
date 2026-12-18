using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Application.Payments;

public interface IPaymentReader
{
    Task<Payment?> FindByReferenceAsync(string reference, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Payment>> GetByCustomerIdAsync(string customerId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Payment>> GetByAgentIdAsync(string agentId, CancellationToken cancellationToken = default);
}

public sealed record ReconciliationPaymentSnapshot(
    string Reference, int BillerServiceId, decimal BillAmount, decimal FeeAmount, decimal TotalAmount,
    string Status, string? FailureReason, DateTimeOffset CreatedAt);

public interface IReconciliationPaymentReader
{
    Task<IReadOnlyList<ReconciliationPaymentSnapshot>> GetForReconciliationAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken = default);
}
