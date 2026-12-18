using Microsoft.EntityFrameworkCore;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Domain.Billers;

namespace PayLink.Modules.BillerCatalog.Infrastructure.Persistence;

public sealed class EfBillerCatalogReader(BillerCatalogDbContext db) : IBillerCatalogReader, IAdminBillerCatalogReader
{
    public async Task<IReadOnlyList<BillerSummary>> GetActiveBillersAsync(CancellationToken cancellationToken = default)
    {
        var billers = await db.Billers
            .AsNoTracking()
            .Where(b => b.IsActive)
            .Include(b => b.Services.Where(s => s.IsActive))
            .ThenInclude(s => s.RequiredInputFields)
            .OrderBy(b => b.Id)
            .ToListAsync(cancellationToken);

        return billers.Select(CatalogMapper.ToBillerSummary).ToList();
    }

    public async Task<IReadOnlyList<BillerSummary>> GetAllBillersAsync(CancellationToken cancellationToken = default)
    {
        var billers = await db.Billers
            .AsNoTracking()
            .Include(b => b.Services)
            .ThenInclude(s => s.RequiredInputFields)
            .OrderBy(b => b.Id)
            .ToListAsync(cancellationToken);

        return billers.Select(CatalogMapper.ToBillerSummary).ToList();
    }

    public async Task<BillerWithServices?> GetActiveServicesByBillerCodeAsync(string billerCode, CancellationToken cancellationToken = default)
    {
        var normalized = billerCode.Trim().ToUpperInvariant();
        var biller = await db.Billers
            .AsNoTracking()
            .Where(b => b.IsActive && b.Code == normalized)
            .Include(b => b.Services.Where(s => s.IsActive))
            .ThenInclude(s => s.RequiredInputFields)
            .FirstOrDefaultAsync(cancellationToken);

        if (biller is null) return null;

        return new BillerWithServices(
            biller.Id,
            biller.Code,
            biller.Name,
            biller.Services.Select(s => CatalogMapper.ToServiceDetails(biller, s)).ToList());
    }

    public async Task<BillerServiceDetails?> GetServiceByIdAsync(int serviceId, CancellationToken cancellationToken = default)
    {
        var biller = await db.Billers
            .AsNoTracking()
            .Where(b => b.Services.Any(s => s.Id == serviceId))
            .Include(b => b.Services.Where(s => s.Id == serviceId))
            .ThenInclude(s => s.RequiredInputFields)
            .FirstOrDefaultAsync(cancellationToken);

        var service = biller?.Services.FirstOrDefault(s => s.Id == serviceId);
        return biller is null || service is null ? null : CatalogMapper.ToServiceDetails(biller, service);
    }

    public async Task<BillerServiceDetails?> GetServiceByCodeAsync(string serviceCode, CancellationToken cancellationToken = default)
    {
        var normalized = serviceCode.Trim().ToUpperInvariant();
        var biller = await db.Billers
            .AsNoTracking()
            .Where(b => b.Services.Any(s => s.Code == normalized))
            .Include(b => b.Services.Where(s => s.Code == normalized))
            .ThenInclude(s => s.RequiredInputFields)
            .FirstOrDefaultAsync(cancellationToken);

        var service = biller?.Services.FirstOrDefault(s => s.Code == normalized);
        return biller is null || service is null ? null : CatalogMapper.ToServiceDetails(biller, service);
    }
}
