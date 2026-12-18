using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Reconciliation.Application.Reconciliation;
using PayLink.Modules.Reconciliation.Domain.Reconciliation;

namespace PayLink.Modules.Reconciliation.Infrastructure.Persistence;

public sealed class EfSettlementJobRepository(ReconciliationDbContext db) : ISettlementJobRepository
{
    public async Task AddAsync(SettlementJob job, CancellationToken cancellationToken = default)
    {
        db.Jobs.Add(job);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<SettlementJob?> FindAsync(Guid id, CancellationToken cancellationToken = default)
        => db.Jobs.SingleOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<SettlementJob>> ListRecentAsync(int limit = 20, CancellationToken cancellationToken = default)
    {
        if (db.Database.ProviderName?.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) == true)
        {
            var all = await db.Jobs.AsNoTracking().ToListAsync(cancellationToken);
            return all.OrderByDescending(x => x.SubmittedAtUtc).Take(limit).ToList();
        }

        return await db.Jobs.AsNoTracking()
            .OrderByDescending(x => x.SubmittedAtUtc)
            .Take(limit)
            .ToListAsync(cancellationToken);
    }

    public async Task SaveAsync(CancellationToken cancellationToken = default) => await db.SaveChangesAsync(cancellationToken);

    public async Task<IReadOnlyList<Guid>> PendingAsync(CancellationToken cancellationToken = default)
        => await db.Jobs.AsNoTracking().Where(x => x.Status == SettlementJobStatus.Pending)
            .Select(x => x.Id).ToListAsync(cancellationToken);
}
