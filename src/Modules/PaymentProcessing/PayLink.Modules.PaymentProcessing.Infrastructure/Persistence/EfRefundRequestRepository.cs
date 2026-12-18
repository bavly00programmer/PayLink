using Microsoft.EntityFrameworkCore;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

public sealed class EfRefundRequestRepository(PaymentProcessingDbContext db) : IRefundRequestRepository
{
    public async Task AddAsync(RefundRequest request, CancellationToken cancellationToken = default)
    {
        db.RefundRequests.Add(request);
        try { await db.SaveChangesAsync(cancellationToken); }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            if (await HasActiveOrApprovedAsync(request.PaymentReference, cancellationToken))
                throw new InvalidOperationException("An active or approved refund request already exists for this payment.");
            throw;
        }
    }

    public Task<RefundRequest?> FindAsync(Guid id, CancellationToken cancellationToken = default)
        => db.RefundRequests.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task UpdateAsync(RefundRequest request, CancellationToken cancellationToken = default)
        => _ = await db.SaveChangesAsync(cancellationToken);

    public async Task<IReadOnlyList<RefundRequest>> GetPendingAsync(CancellationToken cancellationToken = default)
        => (await db.RefundRequests.AsNoTracking()
                .Where(x => x.Status == RefundRequestStatus.PendingApproval)
                .ToArrayAsync(cancellationToken))
            .OrderBy(x => x.RequestedAtUtc)
            .ToArray();

    public async Task<IReadOnlyList<RefundRequest>> GetByPaymentReferenceAsync(
        string paymentReference,
        CancellationToken cancellationToken = default)
        => (await db.RefundRequests.AsNoTracking()
                .Where(x => x.PaymentReference == paymentReference)
                .ToArrayAsync(cancellationToken))
            .OrderByDescending(x => x.RequestedAtUtc)
            .ToArray();

    public Task<bool> HasActiveOrApprovedAsync(string paymentReference, CancellationToken cancellationToken = default)
        => db.RefundRequests.AnyAsync(
            x => x.PaymentReference == paymentReference
                 && (x.Status == RefundRequestStatus.PendingApproval || x.Status == RefundRequestStatus.Approved),
            cancellationToken);
}
