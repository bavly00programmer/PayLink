using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Notifications.Application.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Persistence;

namespace PayLink.Modules.Notifications.Infrastructure.Notifications;

public sealed class NotificationReader(NotificationsDbContext db) : INotificationReader
{
    public async Task<IReadOnlyList<NotificationStatusItem>> GetByPaymentReferenceAsync(
        string paymentReference,
        CancellationToken cancellationToken = default)
    {
        return await db.Notifications
            .AsNoTracking()
            .Where(n => n.PaymentReference == paymentReference)
            .OrderBy(n => n.Channel)
            .Select(n => new NotificationStatusItem(
                n.Channel,
                n.Status,
                n.CreatedAt,
                n.UpdatedAt,
                n.SentAt,
                n.NextRetryAt))
            .ToListAsync(cancellationToken);
    }
}
