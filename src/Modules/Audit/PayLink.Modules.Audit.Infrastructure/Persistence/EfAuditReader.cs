using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Audit.Application.Auditing;

namespace PayLink.Modules.Audit.Infrastructure.Persistence;

public sealed class EfAuditReader(AuditDbContext db) : IAuditReader
{
    public async Task<AuditLogPage> QueryAsync(AuditLogQuery query, CancellationToken cancellationToken = default)
    {
        var page = Math.Max(1, query.Page);
        var pageSize = Math.Clamp(query.PageSize, 1, 100);

        IQueryable<AuditRecord> baseQuery = db.AuditEntries.AsNoTracking();

        if (!string.IsNullOrWhiteSpace(query.Actor))
        {
            var actor = query.Actor.Trim();
            baseQuery = baseQuery.Where(x => x.ActorId == actor);
        }

        if (!string.IsNullOrWhiteSpace(query.Action))
        {
            var action = query.Action.Trim();
            baseQuery = baseQuery.Where(x => x.Action == action);
        }

        if (!string.IsNullOrWhiteSpace(query.Entity))
        {
            var entity = query.Entity.Trim();
            baseQuery = baseQuery.Where(x => x.EntityType == entity);
        }

        DateTimeOffset? start = query.From.HasValue
            ? new DateTimeOffset(query.From.Value.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc))
            : null;
        DateTimeOffset? end = query.To.HasValue
            ? new DateTimeOffset(query.To.Value.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc))
            : null;

        if (db.Database.ProviderName?.Contains("Sqlite", StringComparison.OrdinalIgnoreCase) == true)
        {
            var rows = await baseQuery.ToListAsync(cancellationToken);
            IEnumerable<AuditRecord> filtered = rows;
            if (start.HasValue) filtered = filtered.Where(x => x.OccurredAt >= start.Value);
            if (end.HasValue) filtered = filtered.Where(x => x.OccurredAt < end.Value);

            var ordered = filtered
                .OrderByDescending(x => x.OccurredAt)
                .ThenByDescending(x => x.Id)
                .ToList();

            var items = ordered
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(ToDto)
                .ToArray();

            return new AuditLogPage(items, page, pageSize, ordered.Count);
        }

        if (start.HasValue) baseQuery = baseQuery.Where(x => x.OccurredAt >= start.Value);
        if (end.HasValue) baseQuery = baseQuery.Where(x => x.OccurredAt < end.Value);

        var totalCount = await baseQuery.CountAsync(cancellationToken);
        var pagedItems = await baseQuery
            .OrderByDescending(x => x.OccurredAt)
            .ThenByDescending(x => x.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new AuditLogEntryDto(
                x.Id, x.ActorId, x.Action, x.EntityType, x.EntityId, x.OccurredAt, x.Details))
            .ToArrayAsync(cancellationToken);

        return new AuditLogPage(pagedItems, page, pageSize, totalCount);
    }

    private static AuditLogEntryDto ToDto(AuditRecord x) => new(
        x.Id, x.ActorId, x.Action, x.EntityType, x.EntityId, x.OccurredAt, x.Details);
}
