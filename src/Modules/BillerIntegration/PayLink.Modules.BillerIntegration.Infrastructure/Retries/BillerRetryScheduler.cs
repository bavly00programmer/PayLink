using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Domain.Retries;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;

namespace PayLink.Modules.BillerIntegration.Infrastructure.Retries;

public sealed class BillerRetryScheduler(
    IServiceScopeFactory scopeFactory,
    TimeProvider timeProvider,
    IOptions<BillerRetryOptions> options,
    ILogger<BillerRetryScheduler>? logger = null) : IBillerRetryScheduler
{
    public async Task ScheduleAsync(
        string paymentReference,
        string billerCode,
        IReadOnlyDictionary<string, string>? customerInput,
        CancellationToken cancellationToken = default)
    {
        var normalizedReference = paymentReference.Trim();

        // Always use an independent scope and CancellationToken.None so a timed-out or
        // disposing HTTP request scope cannot abort retry-job persistence.
        await using var scope = scopeFactory.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<BillerIntegrationDbContext>();

        var exists = await db.BillerRetryJobs
            .AsNoTracking()
            .AnyAsync(x => x.PaymentReference == normalizedReference, CancellationToken.None);

        if (exists)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var intervals = options.Value.GetEffectiveRetryIntervals();
        var firstDelay = intervals[0];

        var job = BillerRetryJob.Create(
            normalizedReference,
            billerCode,
            customerInput,
            now.Add(firstDelay),
            now);

        db.BillerRetryJobs.Add(job);

        try
        {
            await db.SaveChangesAsync(CancellationToken.None);
        }
        catch (DbUpdateException ex)
        {
            logger?.LogDebug(
                ex,
                "Retry job for payment reference {PaymentReference} already exists.",
                normalizedReference);
        }
    }
}
