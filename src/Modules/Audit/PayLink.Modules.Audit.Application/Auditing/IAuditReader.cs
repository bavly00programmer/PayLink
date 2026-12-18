namespace PayLink.Modules.Audit.Application.Auditing;

public sealed record AuditLogQuery(
    string? Actor = null,
    string? Action = null,
    string? Entity = null,
    DateOnly? From = null,
    DateOnly? To = null,
    int Page = 1,
    int PageSize = 20);

public sealed record AuditLogEntryDto(
    long Id,
    string ActorId,
    string Action,
    string EntityType,
    string EntityId,
    DateTimeOffset OccurredAt,
    string? Details);

public sealed record AuditLogPage(
    IReadOnlyList<AuditLogEntryDto> Items,
    int Page,
    int PageSize,
    int TotalCount);

public interface IAuditReader
{
    Task<AuditLogPage> QueryAsync(AuditLogQuery query, CancellationToken cancellationToken = default);
}
