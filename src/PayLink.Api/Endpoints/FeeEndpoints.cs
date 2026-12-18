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
            IFeesAndCommissionsService fees,
            CancellationToken cancellationToken) =>
        {
            try
            {
                var promotion = await fees.CreatePromotionAsync(request, cancellationToken);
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
            IFeesAndCommissionsService fees,
            CancellationToken cancellationToken) =>
        {
            var disabled = await fees.DisablePromotionAsync(promotionId, cancellationToken);
            return disabled ? Results.NoContent() : Results.NotFound();
        })
        .WithName("DisableFeePromotion")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }
}
