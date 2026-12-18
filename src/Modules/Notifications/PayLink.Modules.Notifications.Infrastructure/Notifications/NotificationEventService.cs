using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using PayLink.BuildingBlocks.Contracts;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.Notifications.Application.Notifications;
using PayLink.Modules.Notifications.Domain.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Persistence;

namespace PayLink.Modules.Notifications.Infrastructure.Notifications;

/// <summary>
/// Turns payment outcome events into one persisted <c>Pending</c>
/// <see cref="Notification"/> row per available channel. This is the fast
/// part of the Observer subscriber: it only resolves the biller display name,
/// renders the FR-22 template and inserts rows — actual channel delivery is
/// performed later by <see cref="NotificationDispatcher"/> so a slow or down
/// gateway never sits inside the event-bus loop.
/// </summary>
public sealed class NotificationEventService(
    NotificationsDbContext db,
    IBillerCatalogReader catalogReader,
    ICustomerContactProvider contactProvider,
    ILogger<NotificationEventService>? logger = null)
{
    public Task<IReadOnlyList<Notification>> HandleCompletedAsync(
        PaymentCompletedIntegrationEvent completedEvent,
        CancellationToken cancellationToken = default)
        => CreatePendingNotificationsAsync(
            completedEvent.PaymentReference,
            completedEvent.CustomerId,
            completedEvent.BillerServiceId,
            completedEvent.OccurredAt,
            billerName => NotificationTemplates.RenderCompleted(
                billerName,
                completedEvent.PaymentReference,
                completedEvent.BillAmount,
                completedEvent.ServiceFee,
                completedEvent.TotalAmount),
            cancellationToken);

    public Task<IReadOnlyList<Notification>> HandleFailedAsync(
        PaymentFailedIntegrationEvent failedEvent,
        CancellationToken cancellationToken = default)
        => CreatePendingNotificationsAsync(
            failedEvent.PaymentReference,
            failedEvent.CustomerId,
            failedEvent.BillerServiceId,
            failedEvent.OccurredAt,
            billerName => NotificationTemplates.RenderFailed(
                billerName,
                failedEvent.PaymentReference,
                failedEvent.BillAmount,
                failedEvent.ServiceFee,
                failedEvent.TotalAmount,
                failedEvent.FailureReason),
            cancellationToken);

    public Task<IReadOnlyList<Notification>> HandleRefundCreditedAsync(
        RefundCreditedIntegrationEvent refundEvent, CancellationToken cancellationToken = default)
        => CreatePendingNotificationsAsync(
            $"REF-{refundEvent.RefundRequestId}", refundEvent.CustomerId, refundEvent.BillerServiceId,
            refundEvent.OccurredAt, _ => NotificationTemplates.RenderRefundCredited(
                refundEvent.PaymentReference, refundEvent.Amount), cancellationToken);

    private async Task<IReadOnlyList<Notification>> CreatePendingNotificationsAsync(
        string paymentReference,
        string customerId,
        int billerServiceId,
        DateTimeOffset occurredAt,
        Func<string, NotificationTemplate> render,
        CancellationToken cancellationToken)
    {
        var contact = await contactProvider.GetContactAsync(customerId, cancellationToken);
        if (contact is null || contact.AvailableTargets.Count == 0)
        {
            logger?.LogDebug(
                "No notification contact available for customer {CustomerId} (payment {PaymentReference}); skipping notifications.",
                customerId,
                paymentReference);
            return [];
        }

        var billerName = await ResolveBillerNameAsync(billerServiceId, cancellationToken);
        var template = render(billerName);
        var createdAt = occurredAt.ToUniversalTime();

        // Idempotent per (payment, channel): a redelivered event must not
        // duplicate rows. The unique index in the schema is the backstop.
        var existingChannels = await db.Notifications
            .AsNoTracking()
            .Where(n => n.PaymentReference == paymentReference)
            .Select(n => n.Channel)
            .ToListAsync(cancellationToken);
        var existing = existingChannels.ToHashSet();

        var created = new List<Notification>();
        foreach (var (channel, recipient) in contact.AvailableTargets)
        {
            if (existing.Contains(channel))
            {
                continue;
            }

            var notification = Notification.CreatePending(
                paymentReference,
                customerId,
                billerServiceId,
                channel,
                recipient,
                template.Subject,
                template.Message,
                createdAt);
            db.Notifications.Add(notification);
            created.Add(notification);
        }

        if (created.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        return created;
    }

    private async Task<string> ResolveBillerNameAsync(int billerServiceId, CancellationToken cancellationToken)
    {
        var service = await catalogReader.GetServiceByIdAsync(billerServiceId, cancellationToken);
        if (string.IsNullOrWhiteSpace(service?.BillerName))
        {
            logger?.LogWarning(
                "Biller service {BillerServiceId} not found in Biller Catalog; notification will use a generic biller name.",
                billerServiceId);
            return $"Biller service #{billerServiceId}";
        }

        return service.BillerName;
    }
}
