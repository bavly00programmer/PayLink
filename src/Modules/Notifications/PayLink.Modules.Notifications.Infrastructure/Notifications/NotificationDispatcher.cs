using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PayLink.Modules.Notifications.Application.Notifications;
using PayLink.Modules.Notifications.Domain.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Persistence;

namespace PayLink.Modules.Notifications.Infrastructure.Notifications;

/// <summary>
/// Performs the initial delivery attempt for one persisted notification:
/// success marks it <c>Sent</c>; any sender failure (or a missing sender for
/// the channel) marks it <c>PendingRetry</c> with <c>RetryCount</c> still 0.
/// Retries themselves are owned by the issue-10 retry worker. Each channel is
/// dispatched independently, so one gateway outage never blocks the others.
/// </summary>
public sealed class NotificationDispatcher(
    NotificationsDbContext db,
    IEnumerable<INotificationChannelSender> senders,
    TimeProvider timeProvider,
    ILogger<NotificationDispatcher>? logger = null)
{
    private readonly IReadOnlyList<INotificationChannelSender> _senders = senders.ToList();

    public async Task DispatchAsync(Guid notificationId, CancellationToken cancellationToken = default)
    {
        var notification = await db.Notifications
            .FirstOrDefaultAsync(n => n.Id == notificationId, cancellationToken);

        if (notification is null || notification.Status != NotificationStatus.Pending)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var sender = _senders.FirstOrDefault(s => s.Channel == notification.Channel);

        if (sender is null)
        {
            notification.MarkPendingRetry(
                now,
                now,
                $"No notification sender registered for channel '{notification.Channel}'.");
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        try
        {
            await sender.SendAsync(
                new NotificationMessage(
                    notification.Channel,
                    notification.Recipient,
                    notification.Subject,
                    notification.Message,
                    notification.PaymentReference),
                cancellationToken);

            notification.MarkSent(now);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger?.LogWarning(
                ex,
                "Initial dispatch failed for {Channel} notification {NotificationId} (payment {PaymentReference}); marked PendingRetry.",
                notification.Channel,
                notification.Id,
                notification.PaymentReference);

            // Issue 09 semantics: initial failure keeps RetryCount at 0 and is
            // due immediately; the issue-10 worker owns backoff and counting.
            notification.MarkPendingRetry(now, now, ex.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
    }
}
