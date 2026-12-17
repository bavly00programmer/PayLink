using PayLink.Modules.Notifications.Domain.Notifications;

namespace PayLink.Tests.Notifications;

public sealed class NotificationRetryDomainTests
{
    private static readonly DateTimeOffset BaseTime = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    private static Notification CreatePendingRetryNotification()
    {
        var notification = Notification.CreatePending(
            "PAY-RETRY-1",
            "customer-1",
            billerServiceId: 1,
            NotificationChannel.SMS,
            recipient: "+201000000000",
            subject: "Payment completed",
            message: "Payment completed. Reference: PAY-RETRY-1.",
            createdAt: BaseTime);

        notification.MarkPendingRetry(BaseTime, BaseTime, "Initial SMS failure");
        return notification;
    }

    [Fact]
    public void RecordRetryFailure_Transitions_Through_Three_Retries_To_Undelivered()
    {
        var notification = CreatePendingRetryNotification();
        TimeSpan[] delays =
        [
            TimeSpan.FromSeconds(5),
            TimeSpan.FromSeconds(15),
            TimeSpan.FromSeconds(30)
        ];

        // Retry 1 fails -> RetryCount = 1, still PendingRetry
        notification.RecordRetryFailure(BaseTime.AddSeconds(1), delays, "Attempt 2 failed");
        Assert.Equal(NotificationStatus.PendingRetry, notification.Status);
        Assert.Equal(1, notification.RetryCount);
        Assert.Equal(BaseTime.AddSeconds(1).Add(delays[0]), notification.NextRetryAt);
        Assert.Equal("Attempt 2 failed", notification.LastError);

        // Retry 2 fails -> RetryCount = 2, still PendingRetry
        notification.RecordRetryFailure(BaseTime.AddSeconds(6), delays, "Attempt 3 failed");
        Assert.Equal(NotificationStatus.PendingRetry, notification.Status);
        Assert.Equal(2, notification.RetryCount);
        Assert.Equal(BaseTime.AddSeconds(6).Add(delays[1]), notification.NextRetryAt);
        Assert.Equal("Attempt 3 failed", notification.LastError);

        // Retry 3 fails -> RetryCount = 3, terminal Undelivered with no NextRetryAt
        notification.RecordRetryFailure(BaseTime.AddSeconds(21), delays, "Attempt 4 failed");
        Assert.Equal(NotificationStatus.Undelivered, notification.Status);
        Assert.Equal(3, notification.RetryCount);
        Assert.Null(notification.NextRetryAt);
        Assert.Null(notification.SentAt);
        Assert.Equal("Attempt 4 failed", notification.LastError);

        // Subsequent calls are no-ops once Undelivered
        notification.RecordRetryFailure(BaseTime.AddSeconds(60), delays, "Should be ignored");
        Assert.Equal(NotificationStatus.Undelivered, notification.Status);
        Assert.Equal(3, notification.RetryCount);
        Assert.Equal("Attempt 4 failed", notification.LastError);
    }

    [Fact]
    public void MarkSent_After_PendingRetry_Sets_Sent_And_Clears_Error_And_NextRetryAt()
    {
        var notification = CreatePendingRetryNotification();
        TimeSpan[] delays = [TimeSpan.FromSeconds(5)];

        notification.RecordRetryFailure(BaseTime.AddSeconds(1), delays, "Transient failure");
        var sentAt = BaseTime.AddSeconds(6);
        notification.MarkSent(sentAt);

        Assert.Equal(NotificationStatus.Sent, notification.Status);
        Assert.Equal(sentAt, notification.SentAt);
        Assert.Null(notification.NextRetryAt);
        Assert.Null(notification.LastError);
        Assert.Equal(1, notification.RetryCount);
    }
}
