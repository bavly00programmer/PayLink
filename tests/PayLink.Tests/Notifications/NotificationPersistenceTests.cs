using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Notifications.Domain.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Persistence;

namespace PayLink.Tests.Notifications;

public sealed class NotificationPersistenceTests
{
    [Fact]
    public async Task Sqlite_Persists_Per_Channel_Notifications_And_RoundTrips_UtcTicks_Timestamps()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseSqlite(connection)
            .Options;

        var createdAt = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
        var attemptedAt = new DateTimeOffset(2026, 12, 17, 12, 0, 5, TimeSpan.Zero);

        await using (var db = new NotificationsDbContext(options))
        {
            await db.Database.EnsureCreatedAsync();

            var sms = Notification.CreatePending(
                "PAY-NOTIF-1",
                "customer-1",
                billerServiceId: 1,
                NotificationChannel.SMS,
                recipient: "+201000000000",
                subject: "Payment completed",
                message: "Payment completed for ElectroCo. Reference: PAY-NOTIF-1.",
                createdAt: createdAt);

            var push = Notification.CreatePending(
                "PAY-NOTIF-1",
                "customer-1",
                billerServiceId: 1,
                NotificationChannel.Push,
                recipient: "simulated-device-token",
                subject: "Payment completed",
                message: "Payment completed for ElectroCo. Reference: PAY-NOTIF-1.",
                createdAt: createdAt);

            sms.MarkPendingRetry(attemptedAt, attemptedAt.AddMinutes(1), "SMS gateway unavailable");

            db.Notifications.AddRange(sms, push);
            await db.SaveChangesAsync();
        }

        await using (var db = new NotificationsDbContext(options))
        {
            var rows = await db.Notifications
                .Where(x => x.PaymentReference == "PAY-NOTIF-1")
                .OrderBy(x => x.Channel)
                .ToListAsync();

            Assert.Equal(2, rows.Count);

            var sms = rows.Single(x => x.Channel == NotificationChannel.SMS);
            Assert.Equal("customer-1", sms.CustomerId);
            Assert.Equal(1, sms.BillerServiceId);
            Assert.Equal("+201000000000", sms.Recipient);
            Assert.Equal(NotificationStatus.PendingRetry, sms.Status);
            Assert.Equal(0, sms.RetryCount);
            Assert.Equal(createdAt, sms.CreatedAt);
            Assert.Equal(attemptedAt.AddMinutes(1), sms.NextRetryAt);

            var push = rows.Single(x => x.Channel == NotificationChannel.Push);
            Assert.Equal(NotificationStatus.Pending, push.Status);
            Assert.Equal(createdAt, push.CreatedAt);
            Assert.Null(push.NextRetryAt);
            Assert.Null(push.SentAt);
            Assert.Null(push.LastError);
        }
    }
}
