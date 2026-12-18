using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.Extensions.Options;
using PayLink.Api.Integrations;
using PayLink.Modules.Accounts.Application.Accounts;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Domain.Billers;
using PayLink.Modules.FeesAndCommissions.Application.Contracts;
using PayLink.Modules.Notifications.Application.Notifications;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Api.Endpoints;

public sealed record InitiatePaymentRequest(
    string CustomerId,
    int BillerServiceId,
    decimal BillAmount,
    IReadOnlyDictionary<string, string>? CustomerInput = null);

public sealed record PaymentHistoryItem(string Status, DateTimeOffset OccurredAt);
public sealed record RefundRequestBody(decimal Amount, string DisputeReason);
public sealed record ApproveRefundBody(string Rationale);
public sealed record RejectRefundBody(string Rationale);

public sealed record PaymentResponse(
    string Reference,
    string CustomerId,
    int BillerServiceId,
    decimal BillAmount,
    decimal FeeAmount,
    decimal TotalAmount,
    string Status,
    IReadOnlyList<PaymentHistoryItem> History,
    string? FailureReason = null,
    string? BillerName = null,
    string? ServiceName = null,
    string? CustomerName = null,
    string? CustomerEmail = null)
{
    public static PaymentResponse From(
        Payment p,
        BillerServiceDetails? service = null,
        AccountIdentityDto? customer = null) => new(
        p.Reference,
        p.CustomerId,
        p.BillerServiceId,
        p.BillAmount,
        p.FeeAmount,
        p.TotalAmount,
        p.Status.ToString(),
        p.History.Select(h => new PaymentHistoryItem(h.Status.ToString(), h.OccurredAt)).ToList(),
        p.FailureReason,
        service?.BillerName,
        service?.Name,
        customer?.FullName,
        customer?.Email);
}

public static class PaymentEndpoints
{
    public static IEndpointRouteBuilder MapPayLinkPayments(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/payments", async (
            InitiatePaymentRequest request,
            HttpContext httpContext,
            PaymentService payments,
            IBillerCatalogReader catalogReader,
            IFeesAndCommissionsService fees,
            IOptions<FeePromotionOptions> promotionOptions,
            TimeProvider clock,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(httpContext.User);
            if (string.IsNullOrWhiteSpace(userId))
                return Results.Unauthorized();

            if (httpContext.User.IsInRole("Customer") && !string.Equals(request.CustomerId, userId, StringComparison.Ordinal))
                return Results.Forbid();

            var idempotencyKey = httpContext.Request.Headers["Idempotency-Key"].ToString();
            if (string.IsNullOrWhiteSpace(idempotencyKey))
                return Results.Problem("The Idempotency-Key header is required.", statusCode: StatusCodes.Status400BadRequest);
            if (string.IsNullOrWhiteSpace(request.CustomerId) || request.BillAmount <= 0)
                return Results.Problem("CustomerId and a positive BillAmount are required.", statusCode: StatusCodes.Status400BadRequest);

            var service = await catalogReader.GetServiceByIdAsync(request.BillerServiceId, cancellationToken);
            if (service is null)
                return Results.Problem($"Biller service '{request.BillerServiceId}' was not found.", statusCode: StatusCodes.Status404NotFound);

            var feeQuote = await fees.CalculateFeeAsync(
                new FeeCalculationRequest(request.BillerServiceId, MapFeeCategory(service.FeeCategory), request.BillAmount),
                cancellationToken);
            var configPromoActive = HasActiveConfigPromotion(service.BillerCode, promotionOptions.Value, clock.GetUtcNow());
            var serviceFee = configPromoActive ? 0.00m : feeQuote.ServiceFee;
            var promotionApplied = configPromoActive || feeQuote.PromotionApplied;

            var agentId = httpContext.User.IsInRole("Agent") ? userId : null;
            var command = new InitiatePaymentCommand(
                request.CustomerId,
                idempotencyKey,
                request.BillerServiceId,
                request.BillAmount,
                serviceFee,
                request.CustomerInput,
                agentId,
                PromotionApplied: promotionApplied);
            var payment = await payments.InitiateAsync(command, cancellationToken);

            return Results.Ok(PaymentResponse.From(payment, service));
        })
        .WithName("InitiatePayment")
        .RequireAuthorization(policy => policy.RequireRole("Customer", "Agent"));

        endpoints.MapGet("/payments", async (
            ClaimsPrincipal user,
            IPaymentReader reader,
            IAdminBillerCatalogReader adminCatalog,
            IAccountManagementService accounts,
            CancellationToken cancellationToken) =>
        {
            var userId = GetUserId(user);
            if (string.IsNullOrWhiteSpace(userId))
                return Results.Unauthorized();

            IReadOnlyList<Payment> payments;
            if (user.IsInRole("Customer"))
                payments = await reader.GetByCustomerIdAsync(userId, cancellationToken);
            else if (user.IsInRole("Agent"))
                payments = await reader.GetByAgentIdAsync(userId, cancellationToken);
            else
                return Results.Forbid();

            var billers = await adminCatalog.GetAllBillersAsync(cancellationToken);
            var servicesById = billers.SelectMany(b => b.Services).ToDictionary(s => s.ServiceId);
            var customersById = await accounts.GetAccountIdentitiesAsync(
                payments.Select(p => p.CustomerId),
                cancellationToken);

            return Results.Ok(payments
                .Select(p => PaymentResponse.From(
                    p,
                    servicesById.GetValueOrDefault(p.BillerServiceId),
                    customersById.GetValueOrDefault(p.CustomerId)))
                .ToList());
        })
        .WithName("GetPayments")
        .RequireAuthorization(policy => policy.RequireRole("Customer", "Agent"));

        endpoints.MapGet("/payments/{reference}", async (
            string reference,
            ClaimsPrincipal user,
            IPaymentReader reader,
            IBillerCatalogReader catalogReader,
            CancellationToken cancellationToken) =>
        {
            var (payment, error) = await AuthorizePaymentAccessAsync(reference, user, reader, cancellationToken);
            if (error is not null)
                return error;

            var service = await catalogReader.GetServiceByIdAsync(payment!.BillerServiceId, cancellationToken);
            return Results.Ok(PaymentResponse.From(payment!, service));
        })
        .WithName("GetPayment")
        .RequireAuthorization(policy => policy.RequireRole("Customer", "Agent", "SupportEmployee"));

        endpoints.MapGet("/payments/{reference}/notifications", async (
            string reference,
            ClaimsPrincipal user,
            IPaymentReader paymentReader,
            INotificationReader notificationReader,
            CancellationToken cancellationToken) =>
        {
            var (_, error) = await AuthorizePaymentAccessAsync(reference, user, paymentReader, cancellationToken);
            if (error is not null)
                return error;

            var notifications = await notificationReader.GetByPaymentReferenceAsync(reference, cancellationToken);
            return Results.Ok(notifications);
        })
        .WithName("GetPaymentNotifications")
        .RequireAuthorization(policy => policy.RequireRole("Customer", "Agent", "SupportEmployee"));

        endpoints.MapGet("/payments/{reference}/refund-requests", async (
            string reference,
            ClaimsPrincipal user,
            IPaymentReader paymentReader,
            RefundService refunds,
            CancellationToken cancellationToken) =>
        {
            var (_, error) = await AuthorizePaymentAccessAsync(reference, user, paymentReader, cancellationToken);
            if (error is not null)
                return error;

            var items = await refunds.GetByPaymentReferenceAsync(reference, cancellationToken);
            return Results.Ok(items);
        })
        .WithName("GetPaymentRefundRequests")
        .RequireAuthorization(policy => policy.RequireRole("Customer", "Agent", "SupportEmployee"));

        endpoints.MapPost("/payments/{reference}/refund-requests", async (
            string reference, RefundRequestBody request, ClaimsPrincipal user, RefundService refunds,
            CancellationToken cancellationToken) =>
        {
            var customerId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
            if (customerId is null) return Results.Unauthorized();
            try
            {
                var result = await refunds.RequestAsync(customerId, reference, request.Amount, request.DisputeReason, cancellationToken);
                return Results.Created($"/support/refund-requests/{result.Id}", result);
            }
            catch (ArgumentException ex) { return Results.BadRequest(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        })
        .WithName("RequestPaymentRefund")
        .RequireAuthorization(policy => policy.RequireRole("Customer"));

        endpoints.MapGet("/support/refund-requests", async (RefundService refunds, CancellationToken cancellationToken) =>
            Results.Ok(await refunds.GetPendingAsync(cancellationToken)))
            .WithName("GetPendingRefundRequests")
            .RequireAuthorization(policy => policy.RequireRole("SupportEmployee"));

        endpoints.MapPost("/support/refund-requests/{id:guid}/approve", async (
            Guid id, ApproveRefundBody request, ClaimsPrincipal user, RefundService refunds, CancellationToken cancellationToken) =>
        {
            var supportId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
            if (supportId is null) return Results.Unauthorized();
            try
            {
                var result = await refunds.ApproveAsync(id, supportId, request.Rationale, cancellationToken);
                return result is null ? Results.NotFound() : Results.Ok(result);
            }
            catch (ArgumentException ex) { return Results.BadRequest(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        })
        .WithName("ApproveRefundRequest")
        .RequireAuthorization(policy => policy.RequireRole("SupportEmployee"));

        endpoints.MapPost("/support/refund-requests/{id:guid}/reject", async (
            Guid id, RejectRefundBody request, ClaimsPrincipal user, RefundService refunds, CancellationToken cancellationToken) =>
        {
            var supportId = user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");
            if (supportId is null) return Results.Unauthorized();
            try
            {
                var result = await refunds.RejectAsync(id, supportId, request.Rationale, cancellationToken);
                return result is null ? Results.NotFound() : Results.Ok(result);
            }
            catch (ArgumentException ex) { return Results.BadRequest(new { message = ex.Message }); }
            catch (InvalidOperationException ex) { return Results.Conflict(new { message = ex.Message }); }
        })
        .WithName("RejectRefundRequest")
        .RequireAuthorization(policy => policy.RequireRole("SupportEmployee"));

        return endpoints;
    }

    private static async Task<(Payment? Payment, IResult? Error)> AuthorizePaymentAccessAsync(
        string reference,
        ClaimsPrincipal user,
        IPaymentReader reader,
        CancellationToken cancellationToken)
    {
        var userId = GetUserId(user);
        if (string.IsNullOrWhiteSpace(userId))
            return (null, Results.Unauthorized());

        var payment = await reader.FindByReferenceAsync(reference, cancellationToken);
        if (payment is null)
            return (null, Results.NotFound());

        if (user.IsInRole("Customer") && !string.Equals(payment.CustomerId, userId, StringComparison.Ordinal))
            return (null, Results.Forbid());

        if (user.IsInRole("Agent") && !string.Equals(payment.AgentId, userId, StringComparison.Ordinal))
            return (null, Results.Forbid());

        return (payment, null);
    }

    private static string? GetUserId(ClaimsPrincipal user)
        => user.FindFirstValue(ClaimTypes.NameIdentifier) ?? user.FindFirstValue("sub");

    private static bool HasActiveConfigPromotion(string billerCode, FeePromotionOptions options, DateTimeOffset now)
        => options.Promotions.Any(p =>
            string.Equals(p.BillerCode, billerCode, StringComparison.OrdinalIgnoreCase)
            && now >= p.StartUtc
            && now <= p.EndUtc);

    private static FeeServiceCategory MapFeeCategory(ServiceFeeCategory category) => category switch
    {
        ServiceFeeCategory.Electricity => FeeServiceCategory.Electricity,
        ServiceFeeCategory.Water => FeeServiceCategory.Water,
        ServiceFeeCategory.MobileTopUp => FeeServiceCategory.MobileTopUp,
        ServiceFeeCategory.Internet => FeeServiceCategory.Internet,
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, "Unsupported fee category.")
    };
}
