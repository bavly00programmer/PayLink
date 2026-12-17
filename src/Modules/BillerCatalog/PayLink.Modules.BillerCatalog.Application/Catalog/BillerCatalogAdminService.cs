using PayLink.Modules.Audit.Application.Auditing;
using PayLink.Modules.BillerCatalog.Domain.Billers;

namespace PayLink.Modules.BillerCatalog.Application.Catalog;

public sealed record CreateBillerCommand(string Code, string Name, bool IsActive = true);

public sealed record UpdateBillerCommand(string Name);

public sealed record AddBillerServiceCommand(
    string Code,
    string Name,
    ServiceFeeCategory FeeCategory,
    BillerIntegrationMode IntegrationMode,
    decimal MinAmount,
    decimal MaxAmount,
    IReadOnlyList<RequiredInputFieldDto> RequiredInputFields,
    bool IsActive = true);

public sealed record UpdateBillerServiceCommand(
    string Name,
    ServiceFeeCategory FeeCategory,
    BillerIntegrationMode IntegrationMode,
    decimal MinAmount,
    decimal MaxAmount,
    IReadOnlyList<RequiredInputFieldDto> RequiredInputFields);

public sealed class BillerCatalogAdminService(
    IBillerCatalogRepository repository,
    IAuditLogger auditLogger,
    TimeProvider timeProvider)
{
    public async Task<BillerSummary> CreateBillerAsync(
        CreateBillerCommand command,
        string actorId,
        CancellationToken cancellationToken = default)
    {
        var biller = Biller.Create(command.Code, command.Name, command.IsActive);
        if (await repository.FindBillerByCodeAsync(biller.Code, cancellationToken) is not null)
            throw new DuplicateCatalogCodeException($"Biller code '{biller.Code}' already exists.");

        await repository.AddBillerAsync(biller, cancellationToken);
        await LogAuditAsync(actorId, "BillerCreated", "Biller", biller.Id.ToString(), $"Code={biller.Code}", cancellationToken);
        return CatalogMapper.ToBillerSummary(biller);
    }

    public async Task<BillerSummary> UpdateBillerAsync(
        int billerId,
        UpdateBillerCommand command,
        string actorId,
        CancellationToken cancellationToken = default)
    {
        var biller = await RequireBillerAsync(billerId, cancellationToken);
        biller.Update(command.Name);
        await repository.UpdateBillerAsync(biller, cancellationToken);
        await LogAuditAsync(actorId, "BillerUpdated", "Biller", biller.Id.ToString(), $"Name={biller.Name}", cancellationToken);
        return CatalogMapper.ToBillerSummary(biller);
    }

    public async Task<BillerSummary> SetBillerActiveAsync(
        int billerId,
        bool isActive,
        string actorId,
        CancellationToken cancellationToken = default)
    {
        var biller = await RequireBillerAsync(billerId, cancellationToken);
        biller.SetActive(isActive);
        await repository.UpdateBillerAsync(biller, cancellationToken);
        await LogAuditAsync(
            actorId,
            isActive ? "BillerEnabled" : "BillerDisabled",
            "Biller",
            biller.Id.ToString(),
            null,
            cancellationToken);
        return CatalogMapper.ToBillerSummary(biller);
    }

    public async Task<BillerServiceDetails> AddServiceAsync(
        int billerId,
        AddBillerServiceCommand command,
        string actorId,
        CancellationToken cancellationToken = default)
    {
        var biller = await RequireBillerAsync(billerId, cancellationToken);
        var normalizedCode = command.Code?.Trim().ToUpperInvariant() ?? string.Empty;
        if (!string.IsNullOrWhiteSpace(normalizedCode)
            && await repository.ServiceCodeExistsAsync(normalizedCode, excludeServiceId: null, cancellationToken))
        {
            throw new DuplicateCatalogCodeException($"Service code '{normalizedCode}' already exists.");
        }

        var service = biller.AddService(
            command.Code ?? string.Empty,
            command.Name,
            command.FeeCategory,
            command.IntegrationMode,
            command.MinAmount,
            command.MaxAmount,
            ToDomainFields(command.RequiredInputFields),
            command.IsActive);

        await repository.UpdateBillerAsync(biller, cancellationToken);
        await LogAuditAsync(actorId, "BillerServiceCreated", "BillerService", service.Id.ToString(), $"Code={service.Code}", cancellationToken);
        return CatalogMapper.ToServiceDetails(biller, service);
    }

    public async Task<BillerServiceDetails> UpdateServiceAsync(
        int serviceId,
        UpdateBillerServiceCommand command,
        string actorId,
        CancellationToken cancellationToken = default)
    {
        var (biller, service) = await RequireServiceAsync(serviceId, cancellationToken);
        service.Update(
            command.Name,
            command.FeeCategory,
            command.IntegrationMode,
            command.MinAmount,
            command.MaxAmount,
            ToDomainFields(command.RequiredInputFields));

        await repository.UpdateBillerAsync(biller, cancellationToken);
        await LogAuditAsync(actorId, "BillerServiceUpdated", "BillerService", service.Id.ToString(), $"Name={service.Name}", cancellationToken);
        return CatalogMapper.ToServiceDetails(biller, service);
    }

    public async Task<BillerServiceDetails> SetServiceActiveAsync(
        int serviceId,
        bool isActive,
        string actorId,
        CancellationToken cancellationToken = default)
    {
        var (biller, service) = await RequireServiceAsync(serviceId, cancellationToken);
        service.SetActive(isActive);
        await repository.UpdateBillerAsync(biller, cancellationToken);
        await LogAuditAsync(
            actorId,
            isActive ? "BillerServiceEnabled" : "BillerServiceDisabled",
            "BillerService",
            service.Id.ToString(),
            null,
            cancellationToken);
        return CatalogMapper.ToServiceDetails(biller, service);
    }

    private async Task<Biller> RequireBillerAsync(int billerId, CancellationToken cancellationToken)
        => await repository.FindBillerByIdAsync(billerId, cancellationToken)
           ?? throw new CatalogNotFoundException($"Biller '{billerId}' was not found.");

    private async Task<(Biller Biller, BillerService Service)> RequireServiceAsync(int serviceId, CancellationToken cancellationToken)
    {
        var biller = await repository.FindBillerByServiceIdAsync(serviceId, cancellationToken)
            ?? throw new CatalogNotFoundException($"Biller service '{serviceId}' was not found.");
        var service = biller.Services.First(s => s.Id == serviceId);
        return (biller, service);
    }

    private ValueTask LogAuditAsync(
        string actorId,
        string action,
        string entityType,
        string entityId,
        string? details,
        CancellationToken cancellationToken)
    {
        var normalizedActor = string.IsNullOrWhiteSpace(actorId) ? "system" : actorId.Trim();
        return auditLogger.LogAsync(
            new AuditEntry(normalizedActor, action, entityType, entityId, timeProvider.GetUtcNow(), details),
            cancellationToken);
    }

    private static IEnumerable<RequiredInputField> ToDomainFields(IReadOnlyList<RequiredInputFieldDto> fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        return fields.Select(f => RequiredInputField.Create(f.FieldName, f.DisplayName, f.DataType, f.IsRequired));
    }
}
