using System.Text;
using System.Text.Json;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Infrastructure.Callbacks;

namespace PayLink.Api.Endpoints;

public static class CallbackEndpoints
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static IEndpointRouteBuilder MapPayLinkCallbacks(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapPost("/callbacks/{billerCode}", async (
            string billerCode,
            HttpRequest httpRequest,
            BillerCallbackSignatureVerifier verifier,
            BillerCallbackService callbackService,
            CancellationToken cancellationToken) =>
        {
            using var buffer = new MemoryStream();
            await httpRequest.Body.CopyToAsync(buffer, cancellationToken);
            var rawBytes = buffer.ToArray();

            var signature = httpRequest.Headers["X-Biller-Signature"].FirstOrDefault();
            if (!verifier.Verify(billerCode, rawBytes, signature))
            {
                return Results.Unauthorized();
            }

            BillerCallbackPayload? payload;
            try
            {
                payload = JsonSerializer.Deserialize<BillerCallbackPayload>(rawBytes, JsonOptions);
            }
            catch (JsonException)
            {
                return Results.Problem("Invalid JSON callback payload.", statusCode: StatusCodes.Status400BadRequest);
            }

            if (payload is null ||
                string.IsNullOrWhiteSpace(payload.ExternalEventId) ||
                string.IsNullOrWhiteSpace(payload.PaymentReference) ||
                !TryMapOutcome(payload.Status, out var outcome))
            {
                return Results.Problem(
                    "externalEventId, paymentReference, and a valid status ('Success' or 'Refused') are required.",
                    statusCode: StatusCodes.Status400BadRequest);
            }

            var rawPayload = Encoding.UTF8.GetString(rawBytes);
            var failureReason = outcome == BillerOutcome.Refused
                ? payload.Reason ?? payload.ErrorCode ?? "Biller reported payment failure."
                : null;

            var result = await callbackService.HandleAsync(
                new BillerCallbackCommand(
                    billerCode,
                    payload.ExternalEventId,
                    payload.PaymentReference,
                    outcome,
                    failureReason,
                    rawPayload),
                cancellationToken);

            return result switch
            {
                CallbackHandlingOutcome.Processed => Results.Ok(new { status = "processed" }),
                CallbackHandlingOutcome.DuplicateIgnored or CallbackHandlingOutcome.LateIgnored => Results.Ok(new { status = "ignored" }),
                CallbackHandlingOutcome.TransientFailure => Results.Problem(
                    "Transient error processing biller callback.",
                    statusCode: StatusCodes.Status500InternalServerError),
                _ => Results.StatusCode(StatusCodes.Status500InternalServerError)
            };
        })
        .WithName("BillerCallback")
        .AllowAnonymous();

        return endpoints;
    }

    private static bool TryMapOutcome(string? status, out BillerOutcome outcome)
    {
        if (string.Equals(status, "Success", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase))
        {
            outcome = BillerOutcome.Success;
            return true;
        }

        if (string.Equals(status, "Refused", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(status, "Failed", StringComparison.OrdinalIgnoreCase))
        {
            outcome = BillerOutcome.Refused;
            return true;
        }

        outcome = default;
        return false;
    }

    private sealed record BillerCallbackPayload(
        string? ExternalEventId,
        string? PaymentReference,
        string? Status,
        string? TransactionId,
        string? ErrorCode,
        string? Reason);
}
