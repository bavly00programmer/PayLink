using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

public sealed class EfPaymentRepository : IPaymentRepository
{
    private readonly PaymentProcessingDbContext _db;

    public EfPaymentRepository(PaymentProcessingDbContext db)
    {
        _db = db;
    }

    public Task<Payment?> FindByIdempotencyKeyAsync(string customerId, string idempotencyKey, CancellationToken cancellationToken = default)
        => throw new NotImplementedException(); // skeleton: Red

    public Task AddAsync(Payment payment, CancellationToken cancellationToken = default)
        => throw new NotImplementedException(); // skeleton: Red

    public Task UpdateAsync(Payment payment, CancellationToken cancellationToken = default)
        => throw new NotImplementedException(); // skeleton: Red
}