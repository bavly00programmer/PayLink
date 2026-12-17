using Microsoft.EntityFrameworkCore;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

public sealed partial class EfPaymentRepository : IPaymentReader
{
    public async Task<Payment?> FindByReferenceAsync(string reference, CancellationToken cancellationToken = default)
    {
        var record = await _db.Payments
            .AsNoTracking()
            .Include(p => p.History)
            .FirstOrDefaultAsync(p => p.Reference == reference, cancellationToken);

        return record is null ? null : ToDomain(record);
    }
}