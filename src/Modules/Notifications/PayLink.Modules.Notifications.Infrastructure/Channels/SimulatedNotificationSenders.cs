using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Modules.Notifications.Application.Notifications;
using PayLink.Modules.Notifications.Domain.Notifications;

namespace PayLink.Modules.Notifications.Infrastructure.Channels;

public sealed class NotificationFailureOptions
{
    public const string SectionName = "Notifications";

    public bool SimulateSmsFailure { get; set; }
    public bool SimulateEmailFailure { get; set; }
    public bool SimulatePushFailure { get; set; }

    public bool ShouldFail(NotificationChannel channel) => channel switch
    {
        NotificationChannel.SMS => SimulateSmsFailure,
        NotificationChannel.Email => SimulateEmailFailure,
        NotificationChannel.Push => SimulatePushFailure,
        _ => false
    };
}

// Simulated channel gateways: delivery succeeds unless configured to simulate an
// outage via NotificationFailureOptions. Real SMS/Email/Push providers replace
// these registrations; the dispatcher's per-channel isolation keeps an outage
// in one provider from affecting the others.

internal static class SimulatedChannelFailure
{
    public static void ThrowIfSimulated(
        IOptions<NotificationFailureOptions>? failureOptions,
        NotificationChannel channel)
    {
        if (failureOptions?.Value.ShouldFail(channel) == true)
        {
            throw new InvalidOperationException($"Simulated {channel} gateway outage.");
        }
    }
}

public sealed class SimulatedSmsSender(
    ILogger<SimulatedSmsSender>? logger = null,
    IOptions<NotificationFailureOptions>? failureOptions = null) : INotificationChannelSender
{
    public NotificationChannel Channel => NotificationChannel.SMS;

    public Task SendAsync(NotificationMessage message, CancellationToken cancellationToken = default)
    {
        SimulatedChannelFailure.ThrowIfSimulated(failureOptions, Channel);

        logger?.LogDebug(
            "Simulated SMS to {Recipient} for payment {PaymentReference}: {Message}",
            message.Recipient,
            message.PaymentReference,
            message.Message);
        return Task.CompletedTask;
    }
}

public sealed class SimulatedEmailSender(
    ILogger<SimulatedEmailSender>? logger = null,
    IOptions<NotificationFailureOptions>? failureOptions = null) : INotificationChannelSender
{
    public NotificationChannel Channel => NotificationChannel.Email;

    public Task SendAsync(NotificationMessage message, CancellationToken cancellationToken = default)
    {
        SimulatedChannelFailure.ThrowIfSimulated(failureOptions, Channel);

        logger?.LogDebug(
            "Simulated Email to {Recipient} for payment {PaymentReference} ({Subject}): {Message}",
            message.Recipient,
            message.PaymentReference,
            message.Subject,
            message.Message);
        return Task.CompletedTask;
    }
}

public sealed class SimulatedPushSender(
    ILogger<SimulatedPushSender>? logger = null,
    IOptions<NotificationFailureOptions>? failureOptions = null) : INotificationChannelSender
{
    public NotificationChannel Channel => NotificationChannel.Push;

    public Task SendAsync(NotificationMessage message, CancellationToken cancellationToken = default)
    {
        SimulatedChannelFailure.ThrowIfSimulated(failureOptions, Channel);

        logger?.LogDebug(
            "Simulated Push to {Recipient} for payment {PaymentReference}: {Message}",
            message.Recipient,
            message.PaymentReference,
            message.Message);
        return Task.CompletedTask;
    }
}
