using Microsoft.EntityFrameworkCore;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

public sealed partial class EfPaymentRepository : IPaymentRepository
{
    private readonly PaymentProcessingDbContext _db;

    public EfPaymentRepository(PaymentProcessingDbContext db)
    {
        _db = db;
    }

    public async Task<Payment?> FindByIdempotencyKeyAsync(string customerId, string idempotencyKey, CancellationToken cancellationToken = default)
    {
        var record = await _db.Payments
            .AsNoTracking()
            .Include(p => p.History)
            .FirstOrDefaultAsync(p => p.CustomerId == customerId && p.IdempotencyKey == idempotencyKey, cancellationToken);

        return record is null ? null : ToDomain(record);
    }

    public async Task<Payment?> FindByReferenceForUpdateAsync(string reference, CancellationToken cancellationToken = default)
    {
        var record = await _db.Payments
            .Include(p => p.History)
            .FirstOrDefaultAsync(p => p.Reference == reference, cancellationToken);

        return record is null ? null : ToDomain(record);
    }

    public async Task AddAsync(Payment payment, CancellationToken cancellationToken = default)
    {
        _db.Payments.Add(ToRecord(payment));

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            // The unique index (CustomerId, IdempotencyKey) rejected the insert: someone else won the race.
            _db.ChangeTracker.Clear();

            var alreadyExists = await _db.Payments.AnyAsync(
                p => p.CustomerId == payment.CustomerId && p.IdempotencyKey == payment.IdempotencyKey,
                cancellationToken);

            if (alreadyExists)
                throw new DuplicatePaymentException(payment.CustomerId, payment.IdempotencyKey);

            throw;
        }
    }

    public async Task UpdateAsync(Payment payment, CancellationToken cancellationToken = default)
    {
        var record = _db.ChangeTracker.Entries<PaymentRecord>()
            .FirstOrDefault(e => e.Entity.Reference == payment.Reference)?.Entity
            ?? await _db.Payments
                .Include(p => p.History)
                .SingleAsync(p => p.Reference == payment.Reference, cancellationToken);

        record.Status = payment.Status;
        record.FailureReason = payment.FailureReason;

        // History is append-only: only add the entries that are not stored yet.
        foreach (var entry in payment.History.Skip(record.History.Count))
        {
            record.History.Add(new PaymentHistoryRecord { Status = entry.Status, OccurredAt = entry.OccurredAt });
        }

        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            _db.ChangeTracker.Clear();
            throw new ConcurrentPaymentUpdateException(payment.Reference);
        }
    }

    private static PaymentRecord ToRecord(Payment payment) => new()
    {
        Id = Guid.NewGuid(),
        Reference = payment.Reference,
        CustomerId = payment.CustomerId,
        IdempotencyKey = payment.IdempotencyKey,
        BillerServiceId = payment.BillerServiceId,
        AgentId = payment.AgentId,
        PromotionApplied = payment.PromotionApplied,
        FailureReason = payment.FailureReason,
        BillAmount = payment.BillAmount,
        FeeAmount = payment.FeeAmount,
        Status = payment.Status,
        CreatedAt = payment.History[0].OccurredAt,
        History = payment.History
            .Select(h => new PaymentHistoryRecord { Status = h.Status, OccurredAt = h.OccurredAt })
            .ToList()
    };

    private static Payment ToDomain(PaymentRecord record) => Payment.Restore(
        record.Reference,
        record.CustomerId,
        record.IdempotencyKey,
        record.BillerServiceId,
        record.BillAmount,
        record.FeeAmount,
        record.Status,
        record.History.OrderBy(h => h.Id).Select(h => new PaymentHistoryEntry(h.Status, h.OccurredAt)),
        record.AgentId,
        record.PromotionApplied,
        record.FailureReason);
}
