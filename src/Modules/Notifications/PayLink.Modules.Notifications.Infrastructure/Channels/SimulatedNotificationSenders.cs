using Microsoft.Extensions.Logging;
using PayLink.Modules.Notifications.Application.Notifications;
using PayLink.Modules.Notifications.Domain.Notifications;

namespace PayLink.Modules.Notifications.Infrastructure.Channels;

// Simulated channel gateways: delivery always succeeds and is only logged.
// Real SMS/Email/Push providers replace these registrations; the dispatcher's
// per-channel isolation keeps an outage in one provider from affecting the
// others (issue 10 adds configurable failure injection for demos/tests).

public sealed class SimulatedSmsSender(ILogger<SimulatedSmsSender>? logger = null) : INotificationChannelSender
{
    public NotificationChannel Channel => NotificationChannel.SMS;

    public Task SendAsync(NotificationMessage message, CancellationToken cancellationToken = default)
    {
        logger?.LogDebug(
            "Simulated SMS to {Recipient} for payment {PaymentReference}: {Message}",
            message.Recipient,
            message.PaymentReference,
            message.Message);
        return Task.CompletedTask;
    }
}

public sealed class SimulatedEmailSender(ILogger<SimulatedEmailSender>? logger = null) : INotificationChannelSender
{
    public NotificationChannel Channel => NotificationChannel.Email;

    public Task SendAsync(NotificationMessage message, CancellationToken cancellationToken = default)
    {
        logger?.LogDebug(
            "Simulated Email to {Recipient} for payment {PaymentReference} ({Subject}): {Message}",
            message.Recipient,
            message.PaymentReference,
            message.Subject,
            message.Message);
        return Task.CompletedTask;
    }
}

public sealed class SimulatedPushSender(ILogger<SimulatedPushSender>? logger = null) : INotificationChannelSender
{
    public NotificationChannel Channel => NotificationChannel.Push;

    public Task SendAsync(NotificationMessage message, CancellationToken cancellationToken = default)
    {
        logger?.LogDebug(
            "Simulated Push to {Recipient} for payment {PaymentReference}: {Message}",
            message.Recipient,
            message.PaymentReference,
            message.Message);
        return Task.CompletedTask;
    }
}
