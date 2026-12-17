namespace PayLink.Modules.BillerCatalog.Application.BillerCatalog;

public sealed record RequiredInputFieldDto(
    int Id,
    string FieldName,
    string DisplayName,
    string DataType,
    bool IsRequired);

public sealed record BillerServiceDto(
    int Id,
    string Name,
    string Code,
    decimal MinAmount,
    decimal MaxAmount,
    bool IsActive,
    IReadOnlyList<RequiredInputFieldDto> RequiredInputFields);

public sealed record BillerDto(
    int Id,
    string Name,
    string Code,
    bool IsActive,
    IReadOnlyList<BillerServiceDto> Services);

public sealed record CreateBillerRequest(string Name, string Code);
public sealed record UpdateBillerRequest(string Name, string Code);
public sealed record SetActiveRequest(bool IsActive);

public sealed record CreateBillerServiceRequest(
    string Name,
    string Code,
    decimal MinAmount,
    decimal MaxAmount);

public sealed record UpdateBillerServiceRequest(
    string Name,
    string Code,
    decimal MinAmount,
    decimal MaxAmount);

public sealed record CreateRequiredInputFieldRequest(
    string FieldName,
    string DisplayName,
    string DataType,
    bool IsRequired);

public sealed record UpdateRequiredInputFieldRequest(
    string DisplayName,
    string DataType,
    bool IsRequired);

public interface IBillerCatalogService
{
    Task<IReadOnlyList<BillerDto>> GetActiveBillersAsync(
        CancellationToken cancellationToken = default);

    Task<BillerDto?> GetActiveBillerAsync(
        int billerId,
        CancellationToken cancellationToken = default);

    Task<BillerServiceDto?> GetActiveServiceAsync(
        int serviceId,
        CancellationToken cancellationToken = default);

    Task<BillerDto> CreateBillerAsync(
        CreateBillerRequest request,
        CancellationToken cancellationToken = default);

    Task<BillerDto?> UpdateBillerAsync(
        int billerId,
        UpdateBillerRequest request,
        CancellationToken cancellationToken = default);

    Task<bool> SetBillerActiveAsync(
        int billerId,
        bool isActive,
        CancellationToken cancellationToken = default);

    Task<BillerServiceDto?> AddServiceAsync(
        int billerId,
        CreateBillerServiceRequest request,
        CancellationToken cancellationToken = default);

    Task<BillerServiceDto?> UpdateServiceAsync(
        int serviceId,
        UpdateBillerServiceRequest request,
        CancellationToken cancellationToken = default);

    Task<bool> SetServiceActiveAsync(
        int serviceId,
        bool isActive,
        CancellationToken cancellationToken = default);

    Task<RequiredInputFieldDto?> AddRequiredInputFieldAsync(
        int serviceId,
        CreateRequiredInputFieldRequest request,
        CancellationToken cancellationToken = default);

    Task<RequiredInputFieldDto?> UpdateRequiredInputFieldAsync(
        int fieldId,
        UpdateRequiredInputFieldRequest request,
        CancellationToken cancellationToken = default);
}
