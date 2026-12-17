using Microsoft.AspNetCore.Authorization;
using PayLink.Modules.BillerCatalog.Application.BillerCatalog;

namespace PayLink.Api.Endpoints;

public static class BillerCatalogEndpoints
{
    public static IEndpointRouteBuilder MapPayLinkBillerCatalog(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/billers", async (IBillerCatalogService catalog, CancellationToken ct) =>
            Results.Ok(await catalog.GetActiveBillersAsync(ct)))
            .WithName("GetActiveBillers")
            .AllowAnonymous();

        endpoints.MapGet("/billers/{billerId:int}", async (int billerId, IBillerCatalogService catalog, CancellationToken ct) =>
        {
            var biller = await catalog.GetActiveBillerAsync(billerId, ct);
            return biller is null ? Results.NotFound() : Results.Ok(biller);
        })
        .WithName("GetActiveBiller")
        .AllowAnonymous();

        endpoints.MapPost("/admin/billers", async (CreateBillerRequest request, IBillerCatalogService catalog, CancellationToken ct) =>
        {
            var created = await catalog.CreateBillerAsync(request, ct);
            return Results.Created($"/billers/{created.Id}", created);
        })
        .WithName("CreateBiller")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        endpoints.MapPut("/admin/billers/{billerId:int}", async (int billerId, UpdateBillerRequest request, IBillerCatalogService catalog, CancellationToken ct) =>
        {
            var updated = await catalog.UpdateBillerAsync(billerId, request, ct);
            return updated is null ? Results.NotFound() : Results.Ok(updated);
        })
        .WithName("UpdateBiller")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        endpoints.MapPatch("/admin/billers/{billerId:int}/status", async (int billerId, SetActiveRequest request, IBillerCatalogService catalog, CancellationToken ct) =>
        {
            var updated = await catalog.SetBillerActiveAsync(billerId, request.IsActive, ct);
            return updated ? Results.NoContent() : Results.NotFound();
        })
        .WithName("SetBillerStatus")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        endpoints.MapPost("/admin/billers/{billerId:int}/services", async (int billerId, CreateBillerServiceRequest request, IBillerCatalogService catalog, CancellationToken ct) =>
        {
            var service = await catalog.AddServiceAsync(billerId, request, ct);
            return service is null ? Results.NotFound() : Results.Created($"/billers/{billerId}", service);
        })
        .WithName("AddBillerService")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        endpoints.MapPut("/admin/biller-services/{serviceId:int}", async (int serviceId, UpdateBillerServiceRequest request, IBillerCatalogService catalog, CancellationToken ct) =>
        {
            var service = await catalog.UpdateServiceAsync(serviceId, request, ct);
            return service is null ? Results.NotFound() : Results.Ok(service);
        })
        .WithName("UpdateBillerService")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        endpoints.MapPatch("/admin/biller-services/{serviceId:int}/status", async (int serviceId, SetActiveRequest request, IBillerCatalogService catalog, CancellationToken ct) =>
        {
            var updated = await catalog.SetServiceActiveAsync(serviceId, request.IsActive, ct);
            return updated ? Results.NoContent() : Results.NotFound();
        })
        .WithName("SetBillerServiceStatus")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        endpoints.MapPost("/admin/biller-services/{serviceId:int}/required-fields", async (int serviceId, CreateRequiredInputFieldRequest request, IBillerCatalogService catalog, CancellationToken ct) =>
        {
            var field = await catalog.AddRequiredInputFieldAsync(serviceId, request, ct);
            return field is null ? Results.NotFound() : Results.Created($"/billers", field);
        })
        .WithName("AddRequiredInputField")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        endpoints.MapPut("/admin/required-input-fields/{fieldId:int}", async (
            int fieldId,
            UpdateRequiredInputFieldRequest request,
            IBillerCatalogService catalog,
            CancellationToken ct) =>
        {
            var field = await catalog.UpdateRequiredInputFieldAsync(fieldId, request, ct);
            return field is null ? Results.NotFound() : Results.Ok(field);
        })
        .WithName("UpdateRequiredInputField")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
