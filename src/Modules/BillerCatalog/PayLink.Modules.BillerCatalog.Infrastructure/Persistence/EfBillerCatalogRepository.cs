using Microsoft.EntityFrameworkCore;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Domain.Billers;

namespace PayLink.Modules.BillerCatalog.Infrastructure.Persistence;

public sealed class EfBillerCatalogRepository(BillerCatalogDbContext db) : IBillerCatalogRepository
{
    public Task<Biller?> FindBillerByIdAsync(int billerId, CancellationToken cancellationToken = default)
        => db.Billers
            .Include(b => b.Services)
            .ThenInclude(s => s.RequiredInputFields)
            .FirstOrDefaultAsync(b => b.Id == billerId, cancellationToken);

    public Task<Biller?> FindBillerByCodeAsync(string code, CancellationToken cancellationToken = default)
    {
        var normalized = code.Trim().ToUpperInvariant();
        return db.Billers
            .Include(b => b.Services)
            .ThenInclude(s => s.RequiredInputFields)
            .FirstOrDefaultAsync(b => b.Code == normalized, cancellationToken);
    }

    public Task<Biller?> FindBillerByServiceIdAsync(int serviceId, CancellationToken cancellationToken = default)
        => db.Billers
            .Include(b => b.Services)
            .ThenInclude(s => s.RequiredInputFields)
            .FirstOrDefaultAsync(b => b.Services.Any(s => s.Id == serviceId), cancellationToken);

    public Task<bool> ServiceCodeExistsAsync(string serviceCode, int? excludeServiceId = null, CancellationToken cancellationToken = default)
    {
        var normalized = serviceCode.Trim().ToUpperInvariant();
        return db.BillerServices.AnyAsync(
            s => s.Code == normalized && (!excludeServiceId.HasValue || s.Id != excludeServiceId.Value),
            cancellationToken);
    }

    public async Task AddBillerAsync(Biller biller, CancellationToken cancellationToken = default)
    {
        db.Billers.Add(biller);
        await SaveWithDuplicateGuardAsync(cancellationToken);
    }

    public Task UpdateBillerAsync(Biller biller, CancellationToken cancellationToken = default)
        => SaveWithDuplicateGuardAsync(cancellationToken);

    private async Task SaveWithDuplicateGuardAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
        {
            throw new DuplicateCatalogCodeException("A biller or service with the same code already exists.");
        }
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
        => ex.InnerException?.Message.Contains("UNIQUE", StringComparison.OrdinalIgnoreCase) == true
           || ex.InnerException?.Message.Contains("duplicate", StringComparison.OrdinalIgnoreCase) == true;
}
