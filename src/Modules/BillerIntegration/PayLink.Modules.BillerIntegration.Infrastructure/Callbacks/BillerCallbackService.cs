using System.Collections.Concurrent;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Domain.Callbacks;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;

namespace PayLink.Modules.BillerIntegration.Infrastructure.Callbacks;

public enum CallbackHandlingOutcome
{
    Processed,
    DuplicateIgnored,
    LateIgnored,
    TransientFailure
}

public sealed record BillerCallbackCommand(
    string BillerCode,
    string ExternalEventId,
    string PaymentReference,
    BillerOutcome Outcome,
    string? FailureReason,
    string RawPayload);

public sealed class BillerCallbackService(
    BillerIntegrationDbContext db,
    IPaymentResolutionGateway resolutionGateway,
    TimeProvider timeProvider,
    ILogger<BillerCallbackService> logger)
{
    private static readonly ConcurrentDictionary<string, SemaphoreSlim> EventLocks = new(StringComparer.Ordinal);

    public async Task<CallbackHandlingOutcome> HandleAsync(
        BillerCallbackCommand command,
        CancellationToken cancellationToken = default)
    {
        var normalizedBiller = command.BillerCode.Trim().ToUpperInvariant();
        var normalizedEventId = command.ExternalEventId.Trim();
        var lockKey = $"{normalizedBiller}:{normalizedEventId}";
        var gate = EventLocks.GetOrAdd(lockKey, _ => new SemaphoreSlim(1, 1));

        await gate.WaitAsync(cancellationToken);
        try
        {
            return await HandleCoreAsync(normalizedBiller, normalizedEventId, command, cancellationToken);
        }
        finally
        {
            gate.Release();
        }
    }

    private async Task<CallbackHandlingOutcome> HandleCoreAsync(
        string normalizedBiller,
        string normalizedEventId,
        BillerCallbackCommand command,
        CancellationToken cancellationToken)
    {
        var now = timeProvider.GetUtcNow();

        var existing = await db.BillerCallbacks
            .FirstOrDefaultAsync(
                x => x.BillerCode == normalizedBiller && x.ExternalEventId == normalizedEventId,
                cancellationToken);

        BillerCallback callback;
        if (existing is not null)
        {
            if (existing.Status is BillerCallbackStatus.Processed or BillerCallbackStatus.Processing)
            {
                logger.LogInformation(
                    "Ignoring duplicate biller callback for {BillerCode} event {ExternalEventId} (status: {Status}).",
                    normalizedBiller,
                    normalizedEventId,
                    existing.Status);
                return CallbackHandlingOutcome.DuplicateIgnored;
            }

            existing.RetryProcessing(
                command.Outcome.ToString(),
                command.FailureReason,
                command.RawPayload,
                now);
            try
            {
                await db.SaveChangesAsync(CancellationToken.None);
                callback = existing;
            }
            catch (DbUpdateConcurrencyException)
            {
                logger.LogInformation(
                    "Concurrent retry detected for biller callback {BillerCode} event {ExternalEventId}; ignoring duplicate.",
                    normalizedBiller,
                    normalizedEventId);
                return CallbackHandlingOutcome.DuplicateIgnored;
            }
        }
        else
        {
            callback = BillerCallback.CreateProcessing(
                normalizedBiller,
                normalizedEventId,
                command.PaymentReference,
                command.Outcome.ToString(),
                command.FailureReason,
                command.RawPayload,
                now);

            db.BillerCallbacks.Add(callback);
            try
            {
                await db.SaveChangesAsync(CancellationToken.None);
            }
            catch (DbUpdateException)
            {
                db.Entry(callback).State = EntityState.Detached;

                var raced = await db.BillerCallbacks
                    .AsNoTracking()
                    .FirstOrDefaultAsync(
                        x => x.BillerCode == normalizedBiller && x.ExternalEventId == normalizedEventId,
                        CancellationToken.None);

                if (raced is not null)
                {
                    if (raced.Status == BillerCallbackStatus.Failed)
                    {
                        logger.LogWarning(
                            "Concurrent callback for {BillerCode} event {ExternalEventId} observed Failed state; returning transient failure for retry.",
                            normalizedBiller,
                            normalizedEventId);
                        return CallbackHandlingOutcome.TransientFailure;
                    }

                    logger.LogInformation(
                        "Ignoring concurrent duplicate biller callback for {BillerCode} event {ExternalEventId} (status: {Status}).",
                        normalizedBiller,
                        normalizedEventId,
                        raced.Status);
                    return CallbackHandlingOutcome.DuplicateIgnored;
                }

                throw;
            }
        }

        try
        {
            var applied = await resolutionGateway.ResolveBillerOutcomeAsync(
                command.PaymentReference,
                command.Outcome,
                command.FailureReason,
                CancellationToken.None);

            callback.MarkProcessed(timeProvider.GetUtcNow());
            await db.SaveChangesAsync(CancellationToken.None);

            if (!applied)
            {
                logger.LogInformation(
                    "Late biller callback for {BillerCode} event {ExternalEventId} on payment {PaymentReference} was ignored because the payment is already resolved or not found.",
                    normalizedBiller,
                    normalizedEventId,
                    command.PaymentReference);
                return CallbackHandlingOutcome.LateIgnored;
            }

            return CallbackHandlingOutcome.Processed;
        }
        catch (Exception ex)
        {
            logger.LogError(
                ex,
                "Transient failure resolving biller callback {BillerCode} event {ExternalEventId} for payment {PaymentReference}.",
                normalizedBiller,
                normalizedEventId,
                command.PaymentReference);

            callback.MarkFailed(ex.Message);
            await db.SaveChangesAsync(CancellationToken.None);
            return CallbackHandlingOutcome.TransientFailure;
        }
    }
}
