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
        var error = await TrySendAsync(notification, cancellationToken);
        if (error is null)
        {
            notification.MarkSent(now);
        }
        else
        {
            logger?.LogWarning(
                error,
                "Initial dispatch failed for {Channel} notification {NotificationId} (payment {PaymentReference}); marked PendingRetry.",
                notification.Channel,
                notification.Id,
                notification.PaymentReference);

            // Issue 09 semantics: initial failure keeps RetryCount at 0 and is
            // due immediately; the issue-10 retry loop owns backoff and counting.
            notification.MarkPendingRetry(now, now, error.Message);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    /// <summary>
    /// Executes one retry attempt for a <see cref="NotificationStatus.PendingRetry"/>
    /// notification, enforcing 1 + 3 retry semantics via <see cref="Notification.RecordRetryFailure"/>.
    /// </summary>
    public async Task DispatchRetryAsync(
        Guid notificationId,
        IReadOnlyList<TimeSpan> retryDelays,
        CancellationToken cancellationToken = default)
    {
        var notification = await db.Notifications
            .FirstOrDefaultAsync(n => n.Id == notificationId, cancellationToken);

        if (notification is null || notification.Status != NotificationStatus.PendingRetry)
        {
            return;
        }

        var now = timeProvider.GetUtcNow();
        var error = await TrySendAsync(notification, cancellationToken);
        if (error is null)
        {
            notification.MarkSent(now);
            await db.SaveChangesAsync(cancellationToken);
            return;
        }

        notification.RecordRetryFailure(now, retryDelays, error.Message);

        if (notification.Status == NotificationStatus.Undelivered)
        {
            logger?.LogError(
                error,
                "Notification {NotificationId} ({Channel}, payment {PaymentReference}) marked Undelivered after {RetryCount} retries.",
                notification.Id,
                notification.Channel,
                notification.PaymentReference,
                notification.RetryCount);
        }
        else
        {
            logger?.LogWarning(
                error,
                "Retry {RetryCount} failed for {Channel} notification {NotificationId} (payment {PaymentReference}); next retry at {NextRetryAt}.",
                notification.RetryCount,
                notification.Channel,
                notification.Id,
                notification.PaymentReference,
                notification.NextRetryAt);
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task<Exception?> TrySendAsync(Notification notification, CancellationToken cancellationToken)
    {
        var sender = _senders.FirstOrDefault(s => s.Channel == notification.Channel);
        if (sender is null)
        {
            return new InvalidOperationException(
                $"No notification sender registered for channel '{notification.Channel}'.");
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
            return null;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }
}
