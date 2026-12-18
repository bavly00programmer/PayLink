using Microsoft.EntityFrameworkCore;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

public sealed partial class EfPaymentRepository : IPaymentReader, IReconciliationPaymentReader
{
    public async Task<Payment?> FindByReferenceAsync(string reference, CancellationToken cancellationToken = default)
    {
        var record = await _db.Payments
            .AsNoTracking()
            .Include(p => p.History)
            .FirstOrDefaultAsync(p => p.Reference == reference, cancellationToken);

        return record is null ? null : ToDomain(record);
    }

    public Task<IReadOnlyList<Payment>> GetByCustomerIdAsync(string customerId, CancellationToken cancellationToken = default)
        => ListOrderedByCreatedAtDescAsync(_db.Payments.Where(p => p.CustomerId == customerId), cancellationToken);

    public Task<IReadOnlyList<Payment>> GetByAgentIdAsync(string agentId, CancellationToken cancellationToken = default)
        => ListOrderedByCreatedAtDescAsync(_db.Payments.Where(p => p.AgentId == agentId), cancellationToken);

    private async Task<IReadOnlyList<Payment>> ListOrderedByCreatedAtDescAsync(
        IQueryable<PaymentRecord> query,
        CancellationToken cancellationToken)
    {
        var baseQuery = query
            .AsNoTracking()
            .Include(p => p.History);

        List<PaymentRecord> records;
        if (_db.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            records = (await baseQuery.ToListAsync(cancellationToken))
                .OrderByDescending(p => p.CreatedAt)
                .ToList();
        }
        else
        {
            records = await baseQuery
                .OrderByDescending(p => p.CreatedAt)
                .ToListAsync(cancellationToken);
        }

        return records.Select(ToDomain).ToList();
    }

    public async Task<IReadOnlyList<ReconciliationPaymentSnapshot>> GetForReconciliationAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken = default)
    {
        if (_db.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            var all = await _db.Payments.AsNoTracking()
                .Select(p => new ReconciliationPaymentSnapshot(
                    p.Reference, p.BillerServiceId, p.BillAmount, p.FeeAmount, p.BillAmount + p.FeeAmount,
                    p.Status.ToString(), p.FailureReason, p.CreatedAt))
                .ToListAsync(cancellationToken);
            return all
                .Where(p => p.CreatedAt >= fromUtc && p.CreatedAt < toUtc)
                .OrderBy(p => p.CreatedAt)
                .ToList();
        }

        return await _db.Payments.AsNoTracking()
            .Where(p => p.CreatedAt >= fromUtc && p.CreatedAt < toUtc)
            .OrderBy(p => p.CreatedAt)
            .Select(p => new ReconciliationPaymentSnapshot(
                p.Reference, p.BillerServiceId, p.BillAmount, p.FeeAmount, p.BillAmount + p.FeeAmount,
                p.Status.ToString(), p.FailureReason, p.CreatedAt))
            .ToListAsync(cancellationToken);
    }
}
