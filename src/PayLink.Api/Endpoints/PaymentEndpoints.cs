using System.Security.Claims;
using PayLink.BuildingBlocks.Contracts;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Api.Endpoints;

public sealed record InitiatePaymentRequest(
    string CustomerId,
    int BillerServiceId,
    decimal BillAmount,
    IReadOnlyDictionary<string, string>? CustomerInput = null);

public sealed record PaymentHistoryItem(string Status, DateTimeOffset OccurredAt);

public sealed record PaymentResponse(
    string Reference,
    string CustomerId,
    int BillerServiceId,
    decimal BillAmount,
    decimal FeeAmount,
    decimal TotalAmount,
    string Status,
    IReadOnlyList<PaymentHistoryItem> History)
{
    public static PaymentResponse From(Payment p) => new(
        p.Reference,
        p.CustomerId,
        p.BillerServiceId,
        p.BillAmount,
        p.FeeAmount,
        p.TotalAmount,
        p.Status.ToString(),
        p.History.Select(h => new PaymentHistoryItem(h.Status.ToString(), h.OccurredAt)).ToList());
}

public static class PaymentEndpoints
{
    private const decimal StandardFee = 2.50m;

    public static IEndpointRouteBuilder MapPayLinkPayments(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/payments", async (
            InitiatePaymentRequest request,
            HttpContext httpContext,
            PaymentService payments,
            IConfiguration configuration,
            IFeeCalculator feeCalculator,
            CancellationToken cancellationToken) =>
        {
            var idempotencyKey = httpContext.Request.Headers["Idempotency-Key"].ToString();
            if (string.IsNullOrWhiteSpace(idempotencyKey))
                return Results.Problem("The Idempotency-Key header is required.", statusCode: StatusCodes.Status400BadRequest);
            if (string.IsNullOrWhiteSpace(request.CustomerId) || request.BillAmount <= 0)
                return Results.Problem("CustomerId and a positive BillAmount are required.", statusCode: StatusCodes.Status400BadRequest);

            var useLiveAdapters = configuration.GetValue<bool>("BillerIntegration:UseLiveAdapters");
            var feeAmount = useLiveAdapters
                ? await feeCalculator.CalculateFeeAsync(request.BillerServiceId, request.BillAmount, cancellationToken)
                : StandardFee;

            var agentId = httpContext.User.IsInRole("Agent")
                ? httpContext.User.FindFirstValue(ClaimTypes.NameIdentifier) ?? httpContext.User.FindFirstValue("sub")
                : null;
            var command = new InitiatePaymentCommand(
                request.CustomerId,
                idempotencyKey,
                request.BillerServiceId,
                request.BillAmount,
                feeAmount,
                request.CustomerInput,
                agentId,
                PromotionApplied: feeAmount == 0m);
            var payment = await payments.InitiateAsync(command, cancellationToken);

            return Results.Ok(PaymentResponse.From(payment));
        })
        .WithName("InitiatePayment")
        .AllowAnonymous();

        endpoints.MapGet("/payments/{reference}", async (
            string reference,
            IPaymentReader reader,
            CancellationToken cancellationToken) =>
        {
            var payment = await reader.FindByReferenceAsync(reference, cancellationToken);
            return payment is null ? Results.NotFound() : Results.Ok(PaymentResponse.From(payment));
        })
        .WithName("GetPayment")
        .AllowAnonymous();

        return endpoints;
    }
}
