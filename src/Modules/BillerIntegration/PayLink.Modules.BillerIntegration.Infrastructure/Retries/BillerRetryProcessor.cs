using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Domain.Retries;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;

namespace PayLink.Modules.BillerIntegration.Infrastructure.Retries;

public sealed class BillerRetryProcessor(
    BillerIntegrationDbContext db,
    IBillerRetryCommand retryCommand,
    IPaymentResolutionGateway resolutionGateway,
    TimeProvider timeProvider,
    IOptions<BillerRetryOptions> options,
    ILogger<BillerRetryProcessor> logger)
{
    public async Task<int> ProcessDueJobsAsync(CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var intervals = options.Value.GetEffectiveRetryIntervals();

        var dueJobs = await db.BillerRetryJobs
            .Where(x => x.Status == BillerRetryJobStatus.Pending && x.NextAttemptAt <= now)
            .OrderBy(x => x.NextAttemptAt)
            .ToListAsync(cancellationToken);

        foreach (var job in dueJobs)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                var result = await retryCommand.ExecuteAsync(job.BillerCode, job.PaymentReference, cancellationToken);

                if (result.Outcome is BillerOutcome.Success or BillerOutcome.Refused)
                {
                    var failureReason = result.Outcome == BillerOutcome.Refused
                        ? result.Reason ?? result.ErrorCode
                        : null;

                    await resolutionGateway.ResolveBillerOutcomeAsync(
                        job.PaymentReference,
                        result.Outcome,
                        failureReason,
                        cancellationToken);

                    job.MarkResolved(now);
                }
                else
                {
                    job.RecordFailedAttempt(now, intervals, result.Reason ?? result.ErrorCode ?? "Biller status still pending.");
                }
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "Biller retry processing failed for {BillerCode} payment {PaymentReference} on attempt {AttemptCount}.",
                    job.BillerCode,
                    job.PaymentReference,
                    job.AttemptCount + 1);
                job.RecordFailedAttempt(now, intervals, ex.Message);
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        return dueJobs.Count;
    }
}
