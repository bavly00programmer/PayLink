using System.Data.Common;

namespace PayLink.Modules.Audit.Application.Auditing;

public sealed record AuditEntry(
    string ActorId,
    string Action,
    string EntityType,
    string EntityId,
    DateTimeOffset OccurredAt,
    string? Details = null);

public interface IAuditLogger
{
    ValueTask LogAsync(AuditEntry entry, CancellationToken cancellationToken = default);

    ValueTask LogInTransactionAsync(DbConnection connection, DbTransaction transaction, AuditEntry entry,
        CancellationToken cancellationToken = default) => LogAsync(entry, cancellationToken);
}

public sealed class NoOpAuditLogger : IAuditLogger
{
    public ValueTask LogAsync(AuditEntry entry, CancellationToken cancellationToken = default)
        => ValueTask.CompletedTask;
}
