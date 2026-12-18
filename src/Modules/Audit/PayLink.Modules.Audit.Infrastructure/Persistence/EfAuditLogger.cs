using PayLink.Modules.Audit.Application.Auditing;
using System.Data;
using System.Data.Common;

namespace PayLink.Modules.Audit.Infrastructure.Persistence;

public sealed class EfAuditLogger(AuditDbContext db) : IAuditLogger
{
    public async ValueTask LogAsync(AuditEntry entry, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (string.IsNullOrWhiteSpace(entry.ActorId)) throw new ArgumentException("Actor id is required.", nameof(entry));
        if (string.IsNullOrWhiteSpace(entry.Action)) throw new ArgumentException("Action is required.", nameof(entry));
        if (string.IsNullOrWhiteSpace(entry.EntityType)) throw new ArgumentException("Entity type is required.", nameof(entry));
        if (string.IsNullOrWhiteSpace(entry.EntityId)) throw new ArgumentException("Entity id is required.", nameof(entry));

        db.AuditEntries.Add(new AuditRecord
        {
            ActorId = entry.ActorId.Trim(),
            Action = entry.Action.Trim(),
            EntityType = entry.EntityType.Trim(),
            EntityId = entry.EntityId.Trim(),
            OccurredAt = entry.OccurredAt,
            Details = entry.Details
        });
        await db.SaveChangesAsync(cancellationToken);
    }

    public async ValueTask LogInTransactionAsync(DbConnection connection, DbTransaction transaction,
        AuditEntry entry, CancellationToken cancellationToken = default)
    {
        Validate(entry);
        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = "INSERT INTO audit.audit_entries (ActorId, Action, EntityType, EntityId, OccurredAt, Details) VALUES (@actor, @action, @entityType, @entityId, @occurredAt, @details);";
        AddParameter(command, "@actor", DbType.String, entry.ActorId, 450);
        AddParameter(command, "@action", DbType.String, entry.Action, 128);
        AddParameter(command, "@entityType", DbType.String, entry.EntityType, 128);
        AddParameter(command, "@entityId", DbType.String, entry.EntityId, 128);
        AddParameter(command, "@occurredAt", DbType.DateTimeOffset, entry.OccurredAt);
        AddParameter(command, "@details", DbType.String, (object?)entry.Details ?? DBNull.Value, 4000);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static void Validate(AuditEntry entry)
    {
        ArgumentNullException.ThrowIfNull(entry);
        if (string.IsNullOrWhiteSpace(entry.ActorId)) throw new ArgumentException("Actor id is required.", nameof(entry));
        if (string.IsNullOrWhiteSpace(entry.Action)) throw new ArgumentException("Action is required.", nameof(entry));
        if (string.IsNullOrWhiteSpace(entry.EntityType)) throw new ArgumentException("Entity type is required.", nameof(entry));
        if (string.IsNullOrWhiteSpace(entry.EntityId)) throw new ArgumentException("Entity id is required.", nameof(entry));
    }

    private static void AddParameter(DbCommand command, string name, DbType type, object value, int? size = null)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.DbType = type;
        parameter.Value = value;
        if (size.HasValue) parameter.Size = size.Value;
        command.Parameters.Add(parameter);
    }
}
