using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Domain.Billers;

namespace PayLink.Api.Endpoints;

public sealed record CreateBillerRequest(string Code, string Name, bool IsActive = true);
public sealed record UpdateBillerRequest(string Name);
public sealed record SetStatusRequest(bool IsActive);

public sealed record AddBillerServiceRequest(
    string Code,
    string Name,
    ServiceFeeCategory FeeCategory,
    BillerIntegrationMode IntegrationMode,
    decimal MinAmount,
    decimal MaxAmount,
    IReadOnlyList<RequiredInputFieldDto> RequiredInputFields,
    bool IsActive = true);

public sealed record UpdateBillerServiceRequest(
    string Name,
    ServiceFeeCategory FeeCategory,
    BillerIntegrationMode IntegrationMode,
    decimal MinAmount,
    decimal MaxAmount,
    IReadOnlyList<RequiredInputFieldDto> RequiredInputFields);

public static class BillerCatalogEndpoints
{
    public static IEndpointRouteBuilder MapPayLinkBillerCatalog(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/billers", async (IBillerCatalogReader reader, CancellationToken cancellationToken) =>
            Results.Ok(await reader.GetActiveBillersAsync(cancellationToken)))
            .WithName("GetActiveBillers")
            .AllowAnonymous();

        endpoints.MapGet("/billers/{billerCode}/services", async (string billerCode, IBillerCatalogReader reader, CancellationToken cancellationToken) =>
        {
            var biller = await reader.GetActiveServicesByBillerCodeAsync(billerCode, cancellationToken);
            return biller is null ? Results.NotFound() : Results.Ok(biller);
        })
        .WithName("GetActiveServicesByBillerCode")
        .AllowAnonymous();

        endpoints.MapPost("/admin/billers", (
            CreateBillerRequest request,
            HttpContext http,
            BillerCatalogAdminService admin,
            CancellationToken cancellationToken) =>
            ExecuteAdminAsync(async () =>
            {
                var created = await admin.CreateBillerAsync(
                    new CreateBillerCommand(request.Code, request.Name, request.IsActive),
                    ResolveActor(http),
                    cancellationToken);
                return Results.Created($"/admin/billers/{created.Id}", created);
            }))
            .WithName("AdminCreateBiller")
            .AllowAnonymous();

        endpoints.MapPut("/admin/billers/{billerId:int}", (
            int billerId,
            UpdateBillerRequest request,
            HttpContext http,
            BillerCatalogAdminService admin,
            CancellationToken cancellationToken) =>
            ExecuteAdminAsync(async () => Results.Ok(await admin.UpdateBillerAsync(
                billerId,
                new UpdateBillerCommand(request.Name),
                ResolveActor(http),
                cancellationToken))))
            .WithName("AdminUpdateBiller")
            .AllowAnonymous();

        endpoints.MapPatch("/admin/billers/{billerId:int}/status", (
            int billerId,
            SetStatusRequest request,
            HttpContext http,
            BillerCatalogAdminService admin,
            CancellationToken cancellationToken) =>
            ExecuteAdminAsync(async () => Results.Ok(await admin.SetBillerActiveAsync(
                billerId,
                request.IsActive,
                ResolveActor(http),
                cancellationToken))))
            .WithName("AdminSetBillerStatus")
            .AllowAnonymous();

        endpoints.MapPost("/admin/billers/{billerId:int}/services", (
            int billerId,
            AddBillerServiceRequest request,
            HttpContext http,
            BillerCatalogAdminService admin,
            CancellationToken cancellationToken) =>
            ExecuteAdminAsync(async () =>
            {
                var created = await admin.AddServiceAsync(
                    billerId,
                    new AddBillerServiceCommand(
                        request.Code,
                        request.Name,
                        request.FeeCategory,
                        request.IntegrationMode,
                        request.MinAmount,
                        request.MaxAmount,
                        request.RequiredInputFields ?? [],
                        request.IsActive),
                    ResolveActor(http),
                    cancellationToken);
                return Results.Created($"/admin/services/{created.ServiceId}", created);
            }))
            .WithName("AdminAddBillerService")
            .AllowAnonymous();

        endpoints.MapPut("/admin/services/{serviceId:int}", (
            int serviceId,
            UpdateBillerServiceRequest request,
            HttpContext http,
            BillerCatalogAdminService admin,
            CancellationToken cancellationToken) =>
            ExecuteAdminAsync(async () => Results.Ok(await admin.UpdateServiceAsync(
                serviceId,
                new UpdateBillerServiceCommand(
                    request.Name,
                    request.FeeCategory,
                    request.IntegrationMode,
                    request.MinAmount,
                    request.MaxAmount,
                    request.RequiredInputFields ?? []),
                ResolveActor(http),
                cancellationToken))))
            .WithName("AdminUpdateBillerService")
            .AllowAnonymous();

        endpoints.MapPatch("/admin/services/{serviceId:int}/status", (
            int serviceId,
            SetStatusRequest request,
            HttpContext http,
            BillerCatalogAdminService admin,
            CancellationToken cancellationToken) =>
            ExecuteAdminAsync(async () => Results.Ok(await admin.SetServiceActiveAsync(
                serviceId,
                request.IsActive,
                ResolveActor(http),
                cancellationToken))))
            .WithName("AdminSetBillerServiceStatus")
            .AllowAnonymous();

        return endpoints;
    }

    private static string ResolveActor(HttpContext http)
    {
        var headerActor = http.Request.Headers["X-Actor-Id"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(headerActor)) return headerActor.Trim();
        if (!string.IsNullOrWhiteSpace(http.User.Identity?.Name)) return http.User.Identity.Name;
        return "admin";
    }

    private static async Task<IResult> ExecuteAdminAsync(Func<Task<IResult>> action)
    {
        try
        {
            return await action();
        }
        catch (CatalogNotFoundException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (DuplicateCatalogCodeException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
        catch (ArgumentException ex)
        {
            return Results.Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }
}
