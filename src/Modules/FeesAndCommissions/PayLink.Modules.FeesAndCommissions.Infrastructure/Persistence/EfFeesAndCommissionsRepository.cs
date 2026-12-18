using Microsoft.EntityFrameworkCore;
using PayLink.Modules.FeesAndCommissions.Application.Contracts;
using PayLink.Modules.FeesAndCommissions.Domain.Commissions;
using PayLink.Modules.FeesAndCommissions.Domain.Promotions;

namespace PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence;

public sealed class EfFeesAndCommissionsRepository(FeesAndCommissionsDbContext db) : IPromotionRepository, IAgentCommissionRepository, IAgentCommissionAnalyticsReader
{
    public async Task<Promotion?> GetActiveAsync(int billerServiceId, DateTimeOffset at, CancellationToken cancellationToken = default)
    {
        // Evaluate offset-aware boundaries in .NET so the predicate behaves consistently on SQL Server and SQLite.
        var candidates = await db.Promotions.AsNoTracking()
            .Where(x => x.BillerServiceId == billerServiceId && x.IsEnabled)
            .ToListAsync(cancellationToken);
        return candidates.Where(x => x.IsActiveAt(at)).OrderByDescending(x => x.StartsAt).FirstOrDefault();
    }

    public async Task<IReadOnlyList<Promotion>> GetForBillerAsync(int billerServiceId, CancellationToken cancellationToken = default)
        => (await db.Promotions.AsNoTracking().Where(x => x.BillerServiceId == billerServiceId)
            .ToListAsync(cancellationToken)).OrderByDescending(x => x.StartsAt).ToList();

    public async Task AddAsync(Promotion promotion, CancellationToken cancellationToken = default)
    {
        db.Promotions.Add(promotion);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<bool> DisableAsync(Guid promotionId, CancellationToken cancellationToken = default)
    {
        var promotion = await db.Promotions.FirstOrDefaultAsync(x => x.Id == promotionId, cancellationToken);
        if (promotion is null) return false;
        promotion.Disable();
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public Task<AgentCommission?> GetByPaymentReferenceAsync(string paymentReference, CancellationToken cancellationToken = default)
        => db.AgentCommissions.FirstOrDefaultAsync(x => x.PaymentReference == paymentReference, cancellationToken);

    public async Task<IReadOnlyList<AgentCommission>> GetByAgentIdAsync(string agentId, CancellationToken cancellationToken = default)
        => (await db.AgentCommissions.AsNoTracking()
            .Where(x => x.AgentId == agentId)
            .ToListAsync(cancellationToken))
            .OrderByDescending(x => x.UpdatedAt)
            .ToList();

    public async Task AddAsync(AgentCommission commission, CancellationToken cancellationToken = default)
    {
        db.AgentCommissions.Add(commission);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException)
        {
            db.ChangeTracker.Clear();
            if (await db.AgentCommissions.AnyAsync(x => x.PaymentReference == commission.PaymentReference, cancellationToken))
                throw new InvalidOperationException("A commission decision already exists for this payment.");
            throw;
        }
    }

    public async Task UpdateAsync(AgentCommission commission, CancellationToken cancellationToken = default)
    {
        db.AgentCommissions.Update(commission);
        await db.SaveChangesAsync(cancellationToken);
    }

    public async Task<decimal> GetCreditedTotalAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken = default)
    {
        if (db.Database.ProviderName == "Microsoft.EntityFrameworkCore.Sqlite")
        {
            var rows = await db.AgentCommissions.AsNoTracking()
                .Where(x => x.Status == CommissionStatus.Credited)
                .Select(x => new { x.UpdatedAt, x.Amount })
                .ToListAsync(cancellationToken);
            return rows.Where(x => x.UpdatedAt >= fromUtc && x.UpdatedAt < toUtc).Sum(x => x.Amount);
        }

        return await db.AgentCommissions.AsNoTracking()
            .Where(x => x.Status == CommissionStatus.Credited && x.UpdatedAt >= fromUtc && x.UpdatedAt < toUtc)
            .Select(x => (decimal?)x.Amount).SumAsync(cancellationToken) ?? 0m;
    }
}
