using PayLink.Modules.Audit.Application.Auditing;

namespace PayLink.Api.Endpoints;

public static class AuditEndpoints
{
    public static IEndpointRouteBuilder MapPayLinkAudit(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/admin/audit", async (
            string? actor,
            string? action,
            string? entity,
            DateOnly? from,
            DateOnly? to,
            int? page,
            int? pageSize,
            IAuditReader reader,
            CancellationToken cancellationToken) =>
        {
            if (from.HasValue && to.HasValue && to.Value < from.Value)
                return Results.BadRequest(new { message = "The 'to' date must be on or after 'from'." });

            var result = await reader.QueryAsync(
                new AuditLogQuery(actor, action, entity, from, to, page ?? 1, pageSize ?? 20),
                cancellationToken);
            return Results.Ok(result);
        })
        .WithName("GetAdminAuditLog")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
