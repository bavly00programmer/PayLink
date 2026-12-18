using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using PayLink.Modules.Audit.Application.Auditing;
using PayLink.Modules.Reconciliation.Application.Reconciliation;

namespace PayLink.Api.Endpoints;

public sealed record ReconcileSettlementRequest(int BillerServiceId, DateOnly SettlementDate,
    string FileName, string CsvContent);

public static class ReconciliationEndpoints
{
    public static IEndpointRouteBuilder MapPayLinkReconciliation(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/admin/reconciliation/reports", async (
            ReconcileSettlementRequest request,
            ClaimsPrincipal user,
            ReconciliationService service,
            IAuditLogger audit,
            TimeProvider clock,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var report = await service.ReconcileAsync(request.BillerServiceId, request.SettlementDate,
                    request.FileName, request.CsvContent, cancellationToken);
                var actorId = user.FindFirstValue(ClaimTypes.NameIdentifier)
                    ?? user.FindFirstValue("sub")
                    ?? user.Identity?.Name
                    ?? "admin";
                await audit.LogAsync(new AuditEntry(
                    actorId,
                    "SettlementReconciled",
                    "SettlementReport",
                    report.Id.ToString(),
                    clock.GetUtcNow(),
                    $"BillerServiceId={report.BillerServiceId};SettlementDate={report.SettlementDate};Discrepancies={report.Discrepancies.Count}"), cancellationToken);
                return Results.Created($"/admin/reconciliation/reports/{report.Id}", report);
            }
            catch (ArgumentException ex) { return Results.BadRequest(new { message = ex.Message }); }
            catch (FormatException ex) { return Results.BadRequest(new { message = ex.Message }); }
        })
        .WithName("ReconcileSettlement")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        endpoints.MapGet("/admin/reconciliation/reports/{id:guid}", async (
            Guid id, ReconciliationService service, CancellationToken cancellationToken) =>
        {
            var report = await service.GetAsync(id, cancellationToken);
            return report is null ? Results.NotFound() : Results.Ok(report);
        })
        .WithName("GetReconciliationReport")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
