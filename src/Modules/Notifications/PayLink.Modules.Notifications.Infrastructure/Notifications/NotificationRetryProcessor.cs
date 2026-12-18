using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Modules.Notifications.Domain.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Persistence;

namespace PayLink.Modules.Notifications.Infrastructure.Notifications;

public sealed class NotificationRetryProcessor(
    NotificationsDbContext db,
    NotificationDispatcher dispatcher,
    TimeProvider timeProvider,
    IOptions<NotificationRetryOptions> options,
    ILogger<NotificationRetryProcessor> logger)
{
    public async Task<int> ProcessDueRetriesAsync(CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var retryDelays = options.Value.GetEffectiveRetryIntervals();

        var dueIds = await db.Notifications
            .AsNoTracking()
            .Where(n => n.Status == NotificationStatus.PendingRetry
                        && (n.NextRetryAt == null || n.NextRetryAt <= now))
            .OrderBy(n => n.NextRetryAt)
            .Select(n => n.Id)
            .ToListAsync(cancellationToken);

        foreach (var id in dueIds)
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                await dispatcher.DispatchRetryAsync(id, retryDelays, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "Unhandled error while retrying notification {NotificationId}; will retry on next poll.",
                    id);
            }
        }

        return dueIds.Count;
    }
}
