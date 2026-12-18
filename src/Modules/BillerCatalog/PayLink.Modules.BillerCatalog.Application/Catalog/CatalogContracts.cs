using PayLink.Modules.BillerCatalog.Domain.Billers;

namespace PayLink.Modules.BillerCatalog.Application.Catalog;

public sealed record RequiredInputFieldDto(
    string FieldName,
    string DisplayName,
    string DataType,
    bool IsRequired);

public sealed record BillerServiceDetails(
    int ServiceId,
    int BillerId,
    string BillerCode,
    string BillerName,
    bool BillerIsActive,
    string Code,
    string Name,
    ServiceFeeCategory FeeCategory,
    BillerIntegrationMode IntegrationMode,
    decimal MinAmount,
    decimal MaxAmount,
    bool IsActive,
    IReadOnlyList<RequiredInputFieldDto> RequiredInputFields);

public sealed record BillerSummary(
    int Id,
    string Code,
    string Name,
    bool IsActive,
    IReadOnlyList<BillerServiceDetails> Services);

public sealed record BillerWithServices(
    int Id,
    string Code,
    string Name,
    IReadOnlyList<BillerServiceDetails> Services);

/// <summary>
/// Public read contract for customer discovery (active-only) and internal service resolution by ID or code.
/// </summary>
public interface IBillerCatalogReader
{
    Task<IReadOnlyList<BillerSummary>> GetActiveBillersAsync(CancellationToken cancellationToken = default);
    Task<BillerWithServices?> GetActiveServicesByBillerCodeAsync(string billerCode, CancellationToken cancellationToken = default);
    Task<BillerServiceDetails?> GetServiceByIdAsync(int serviceId, CancellationToken cancellationToken = default);
    Task<BillerServiceDetails?> GetServiceByCodeAsync(string serviceCode, CancellationToken cancellationToken = default);
}

/// <summary>
/// Admin read contract returning both active and inactive billers and services for catalog management.
/// </summary>
public interface IAdminBillerCatalogReader
{
    Task<IReadOnlyList<BillerSummary>> GetAllBillersAsync(CancellationToken cancellationToken = default);
}

public interface IBillerCatalogRepository
{
    Task<Biller?> FindBillerByIdAsync(int billerId, CancellationToken cancellationToken = default);
    Task<Biller?> FindBillerByCodeAsync(string code, CancellationToken cancellationToken = default);
    Task<Biller?> FindBillerByServiceIdAsync(int serviceId, CancellationToken cancellationToken = default);
    Task<bool> ServiceCodeExistsAsync(string serviceCode, int? excludeServiceId = null, CancellationToken cancellationToken = default);
    Task AddBillerAsync(Biller biller, CancellationToken cancellationToken = default);
    Task UpdateBillerAsync(Biller biller, CancellationToken cancellationToken = default);
}

public sealed class CatalogNotFoundException(string message) : Exception(message);

public sealed class DuplicateCatalogCodeException(string message) : Exception(message);
