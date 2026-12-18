using System.Security.Claims;
using PayLink.Modules.Audit.Application.Auditing;
using PayLink.Modules.FeesAndCommissions.Application.Contracts;
using PayLink.Modules.FeesAndCommissions.Domain.Fees;

namespace PayLink.Api.Endpoints;

public static class FeeEndpoints
{
    public static IEndpointRouteBuilder MapPayLinkFees(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/fees/quote", async (
            int billerServiceId,
            FeeServiceCategory category,
            decimal billAmount,
            IFeesAndCommissionsService fees,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var quote = await fees.CalculateFeeAsync(
                    new FeeCalculationRequest(billerServiceId, category, billAmount), cancellationToken);
                return Results.Ok(quote);
            }
            catch (ArgumentOutOfRangeException exception)
            {
                return Results.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
            }
        })
        .WithName("GetFeeQuote")
        .AllowAnonymous();

        endpoints.MapPost("/admin/fees/promotions", async (
            PromotionRequest request,
            ClaimsPrincipal user,
            IFeesAndCommissionsService fees,
            IAuditLogger audit,
            TimeProvider clock,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var promotion = await fees.CreatePromotionAsync(request, cancellationToken);
                await audit.LogAsync(new AuditEntry(
                    GetActorId(user),
                    "PromotionCreated",
                    "Promotion",
                    promotion.Id.ToString(),
                    clock.GetUtcNow(),
                    $"BillerServiceId={promotion.BillerServiceId};Name={promotion.Name}"), cancellationToken);
                return Results.Created($"/admin/fees/promotions/{promotion.Id}", promotion);
            }
            catch (ArgumentException exception)
            {
                return Results.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
            }
        })
        .WithName("CreateFeePromotion")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        endpoints.MapGet("/admin/fees/promotions/{billerServiceId:int}", async (
            int billerServiceId,
            IFeesAndCommissionsService fees,
            CancellationToken cancellationToken) =>
        {
            try
            {
                return Results.Ok(await fees.GetPromotionsAsync(billerServiceId, cancellationToken));
            }
            catch (ArgumentOutOfRangeException exception)
            {
                return Results.Problem(exception.Message, statusCode: StatusCodes.Status400BadRequest);
            }
        })
        .WithName("GetFeePromotions")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        endpoints.MapDelete("/admin/fees/promotions/{promotionId:guid}", async (
            Guid promotionId,
            ClaimsPrincipal user,
            IFeesAndCommissionsService fees,
            IAuditLogger audit,
            TimeProvider clock,
            CancellationToken cancellationToken) =>
        {
            var disabled = await fees.DisablePromotionAsync(promotionId, cancellationToken);
            if (!disabled) return Results.NotFound();
            await audit.LogAsync(new AuditEntry(
                GetActorId(user),
                "PromotionDisabled",
                "Promotion",
                promotionId.ToString(),
                clock.GetUtcNow()), cancellationToken);
            return Results.NoContent();
        })
        .WithName("DisableFeePromotion")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        endpoints.MapGet("/agents/commissions", async (
            ClaimsPrincipal user,
            IFeesAndCommissionsService fees,
            CancellationToken cancellationToken) =>
        {
            var agentId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
            if (string.IsNullOrWhiteSpace(agentId))
                return Results.Unauthorized();

            return Results.Ok(await fees.GetAgentCommissionsAsync(agentId, cancellationToken));
        })
        .WithName("GetAgentCommissions")
        .RequireAuthorization(policy => policy.RequireRole("Agent"));

        return endpoints;
    }

    private static string GetActorId(ClaimsPrincipal user)
        => user.FindFirstValue(ClaimTypes.NameIdentifier)
           ?? user.FindFirstValue("sub")
           ?? user.Identity?.Name
           ?? "admin";
}
