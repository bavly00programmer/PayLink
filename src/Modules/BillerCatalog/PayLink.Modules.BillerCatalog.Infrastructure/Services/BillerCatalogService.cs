using Microsoft.EntityFrameworkCore;
using PayLink.Modules.BillerCatalog.Application.BillerCatalog;
using PayLink.Modules.BillerCatalog.Domain.Entities;
using PayLink.Modules.BillerCatalog.Infrastructure.Persistence;

namespace PayLink.Modules.BillerCatalog.Infrastructure.Services;

public sealed class BillerCatalogService(BillerCatalogDbContext db) : IBillerCatalogService
{
    public async Task<IReadOnlyList<BillerDto>> GetActiveBillersAsync(CancellationToken cancellationToken = default)
    {
        var billers = await db.Billers.AsNoTracking()
            .Where(x => x.IsActive)
            .Include(x => x.Services.Where(s => s.IsActive))
                .ThenInclude(x => x.RequiredInputFields)
            .OrderBy(x => x.Name)
            .ToListAsync(cancellationToken);

        return billers.Select(Map).ToList();
    }

    public async Task<BillerDto?> GetActiveBillerAsync(int billerId, CancellationToken cancellationToken = default)
    {
        var biller = await db.Billers.AsNoTracking()
            .Where(x => x.Id == billerId && x.IsActive)
            .Include(x => x.Services.Where(s => s.IsActive))
                .ThenInclude(x => x.RequiredInputFields)
            .SingleOrDefaultAsync(cancellationToken);

        return biller is null ? null : Map(biller);
    }

    public async Task<BillerServiceDto?> GetActiveServiceAsync(int serviceId, CancellationToken cancellationToken = default)
    {
        var service = await db.BillerServices.AsNoTracking()
            .Where(x => x.Id == serviceId && x.IsActive
                && db.Billers.Any(b => b.Id == x.BillerId && b.IsActive))
            .Include(x => x.RequiredInputFields)
            .SingleOrDefaultAsync(cancellationToken);

        return service is null ? null : Map(service);
    }

    public async Task<BillerDto> CreateBillerAsync(CreateBillerRequest request, CancellationToken cancellationToken = default)
    {
        var code = NormalizeCode(request.Code);
        var exists = await db.Billers.AnyAsync(x => x.Code == code, cancellationToken);
        if (exists) throw new InvalidOperationException($"Biller code '{code}' already exists.");

        var biller = Biller.Create(request.Name, code);
        db.Billers.Add(biller);
        await db.SaveChangesAsync(cancellationToken);
        return Map(biller);
    }

    public async Task<BillerDto?> UpdateBillerAsync(int billerId, UpdateBillerRequest request, CancellationToken cancellationToken = default)
    {
        var biller = await db.Billers
            .Include(x => x.Services)
                .ThenInclude(x => x.RequiredInputFields)
            .SingleOrDefaultAsync(x => x.Id == billerId, cancellationToken);

        if (biller is null) return null;

        var code = NormalizeCode(request.Code);
        var duplicate = await db.Billers.AnyAsync(x => x.Id != billerId && x.Code == code, cancellationToken);
        if (duplicate) throw new InvalidOperationException($"Biller code '{code}' already exists.");

        biller.Update(request.Name, code);
        await db.SaveChangesAsync(cancellationToken);
        return Map(biller);
    }

    public async Task<bool> SetBillerActiveAsync(int billerId, bool isActive, CancellationToken cancellationToken = default)
    {
        var biller = await db.Billers.SingleOrDefaultAsync(x => x.Id == billerId, cancellationToken);
        if (biller is null) return false;

        if (isActive) biller.Enable(); else biller.Disable();
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<BillerServiceDto?> AddServiceAsync(int billerId, CreateBillerServiceRequest request, CancellationToken cancellationToken = default)
    {
        var biller = await db.Billers
            .Include(x => x.Services)
            .SingleOrDefaultAsync(x => x.Id == billerId, cancellationToken);

        if (biller is null) return null;

        var code = NormalizeCode(request.Code);
        if (biller.Services.Any(x => x.Code == code))
            throw new InvalidOperationException($"Service code '{code}' already exists for this biller.");

        var service = biller.AddService(request.Name, code, request.MinAmount, request.MaxAmount);
        await db.SaveChangesAsync(cancellationToken);
        return Map(service);
    }

    public async Task<BillerServiceDto?> UpdateServiceAsync(int serviceId, UpdateBillerServiceRequest request, CancellationToken cancellationToken = default)
    {
        var service = await db.BillerServices
            .Include(x => x.RequiredInputFields)
            .SingleOrDefaultAsync(x => x.Id == serviceId, cancellationToken);
        if (service is null) return null;

        var code = NormalizeCode(request.Code);
        var duplicate = await db.BillerServices.AnyAsync(
            x => x.BillerId == service.BillerId && x.Id != serviceId && x.Code == code,
            cancellationToken);
        if (duplicate) throw new InvalidOperationException($"Service code '{code}' already exists for this biller.");

        service.Update(request.Name, code, request.MinAmount, request.MaxAmount);
        await db.SaveChangesAsync(cancellationToken);
        return Map(service);
    }

    public async Task<bool> SetServiceActiveAsync(int serviceId, bool isActive, CancellationToken cancellationToken = default)
    {
        var service = await db.BillerServices.SingleOrDefaultAsync(x => x.Id == serviceId, cancellationToken);
        if (service is null) return false;

        if (isActive) service.Enable(); else service.Disable();
        await db.SaveChangesAsync(cancellationToken);
        return true;
    }

    public async Task<RequiredInputFieldDto?> AddRequiredInputFieldAsync(
        int serviceId,
        CreateRequiredInputFieldRequest request,
        CancellationToken cancellationToken = default)
    {
        var service = await db.BillerServices
            .Include(x => x.RequiredInputFields)
            .SingleOrDefaultAsync(x => x.Id == serviceId, cancellationToken);
        if (service is null) return null;

        var field = service.AddRequiredInputField(
            request.FieldName, request.DisplayName, request.DataType, request.IsRequired);

        await db.SaveChangesAsync(cancellationToken);
        return Map(field);
    }

    public async Task<RequiredInputFieldDto?> UpdateRequiredInputFieldAsync(
        int fieldId,
        UpdateRequiredInputFieldRequest request,
        CancellationToken cancellationToken = default)
    {
        var field = await db.RequiredInputFields
            .SingleOrDefaultAsync(x => x.Id == fieldId, cancellationToken);
        if (field is null) return null;

        field.Update(request.DisplayName, request.DataType, request.IsRequired);
        await db.SaveChangesAsync(cancellationToken);
        return Map(field);
    }

    private static string NormalizeCode(string code)
    {
        if (string.IsNullOrWhiteSpace(code)) throw new ArgumentException("Code is required.", nameof(code));
        return code.Trim().ToUpperInvariant();
    }

    private static BillerDto Map(Biller biller)
        => new(
            biller.Id,
            biller.Name,
            biller.Code,
            biller.IsActive,
            biller.Services.Select(Map).ToList());

    private static BillerServiceDto Map(BillerService service)
        => new(
            service.Id,
            service.Name,
            service.Code,
            service.MinAmount,
            service.MaxAmount,
            service.IsActive,
            service.RequiredInputFields.Select(Map).ToList());

    private static RequiredInputFieldDto Map(RequiredInputField field)
        => new(field.Id, field.FieldName, field.DisplayName, field.DataType, field.IsRequired);
}
