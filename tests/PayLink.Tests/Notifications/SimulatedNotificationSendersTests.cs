using Microsoft.Extensions.Options;
using PayLink.Modules.Notifications.Application.Notifications;
using PayLink.Modules.Notifications.Domain.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Channels;

namespace PayLink.Tests.Notifications;

public sealed class SimulatedNotificationSendersTests
{
    private static NotificationMessage CreateMessage(NotificationChannel channel) =>
        new(channel, "target-1", "Payment completed", "Body", "PAY-SIM-1");

    [Fact]
    public async Task Senders_Throw_Only_For_Channels_With_Failure_Injection_Enabled()
    {
        var options = Options.Create(new NotificationFailureOptions
        {
            SimulateSmsFailure = true,
            SimulateEmailFailure = false,
            SimulatePushFailure = false
        });

        var sms = new SimulatedSmsSender(failureOptions: options);
        var email = new SimulatedEmailSender(failureOptions: options);
        var push = new SimulatedPushSender(failureOptions: options);

        await Assert.ThrowsAsync<InvalidOperationException>(() => sms.SendAsync(CreateMessage(NotificationChannel.SMS)));
        await email.SendAsync(CreateMessage(NotificationChannel.Email));
        await push.SendAsync(CreateMessage(NotificationChannel.Push));
    }

    [Fact]
    public async Task Email_And_Push_Failure_Hooks_Are_Independent()
    {
        var options = Options.Create(new NotificationFailureOptions
        {
            SimulateSmsFailure = false,
            SimulateEmailFailure = true,
            SimulatePushFailure = true
        });

        var sms = new SimulatedSmsSender(failureOptions: options);
        var email = new SimulatedEmailSender(failureOptions: options);
        var push = new SimulatedPushSender(failureOptions: options);

        await sms.SendAsync(CreateMessage(NotificationChannel.SMS));
        await Assert.ThrowsAsync<InvalidOperationException>(() => email.SendAsync(CreateMessage(NotificationChannel.Email)));
        await Assert.ThrowsAsync<InvalidOperationException>(() => push.SendAsync(CreateMessage(NotificationChannel.Push)));
    }
}
