using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Reconciliation.Application.Reconciliation;
using PayLink.Modules.Reconciliation.Domain.Reconciliation;

namespace PayLink.Modules.Reconciliation.Infrastructure.Persistence;

public sealed class EfSettlementReportRepository(ReconciliationDbContext db) : ISettlementReportRepository
{
    public async Task AddAsync(SettlementReport report, CancellationToken cancellationToken = default)
    {
        db.Reports.Add(report);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<SettlementReport?> FindAsync(Guid id, CancellationToken cancellationToken = default)
        => db.Reports.Include(x => x.Discrepancies).AsNoTracking().SingleOrDefaultAsync(x => x.Id == id, cancellationToken);
}
