using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Notifications.Application.Notifications;
using PayLink.Modules.Notifications.Domain.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Persistence;

namespace PayLink.Tests.Notifications;

public sealed class NotificationDispatcherTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    private sealed class FakeTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class FakeSender(
        NotificationChannel channel,
        Exception? failure = null) : INotificationChannelSender
    {
        private readonly List<NotificationMessage> _sent = [];

        public NotificationChannel Channel => channel;

        public IReadOnlyList<NotificationMessage> Sent => _sent;

        public Task SendAsync(NotificationMessage message, CancellationToken cancellationToken = default)
        {
            if (failure is not null)
            {
                throw failure;
            }

            _sent.Add(message);
            return Task.CompletedTask;
        }
    }

    private static async Task<(NotificationsDbContext Db, NotificationDispatcher Dispatcher)> CreateAsync(
        params INotificationChannelSender[] senders)
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseSqlite(connection)
            .Options;

        var db = new NotificationsDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var dispatcher = new NotificationDispatcher(db, senders, new FakeTimeProvider(Now));
        return (db, dispatcher);
    }

    private static async Task<Notification> SeedPendingAsync(
        NotificationsDbContext db,
        NotificationChannel channel,
        string reference = "PAY-DISP-1")
    {
        var notification = Notification.CreatePending(
            reference,
            "customer-1",
            billerServiceId: 1,
            channel,
            recipient: "target-1",
            subject: "Payment completed",
            message: "Payment completed. Reference: " + reference,
            createdAt: Now.AddMinutes(-1));
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();
        return notification;
    }

    [Fact]
    public async Task Successful_Initial_Dispatch_Marks_Notification_Sent_With_SentAt()
    {
        var sender = new FakeSender(NotificationChannel.SMS);
        var (db, dispatcher) = await CreateAsync(sender);
        var pending = await SeedPendingAsync(db, NotificationChannel.SMS);

        await dispatcher.DispatchAsync(pending.Id);

        var row = await db.Notifications.AsNoTracking().SingleAsync(n => n.Id == pending.Id);
        Assert.Equal(NotificationStatus.Sent, row.Status);
        Assert.Equal(Now, row.SentAt);
        Assert.Equal(0, row.RetryCount);
        Assert.Null(row.LastError);

        var sent = Assert.Single(sender.Sent);
        Assert.Equal(NotificationChannel.SMS, sent.Channel);
        Assert.Equal("target-1", sent.Recipient);
        Assert.Equal("PAY-DISP-1", sent.PaymentReference);
        Assert.Contains("PAY-DISP-1", sent.Message);
    }

    [Fact]
    public async Task Failed_Initial_Dispatch_Marks_PendingRetry_With_Zero_Retries_And_Error()
    {
        var sender = new FakeSender(NotificationChannel.SMS, new HttpRequestException("SMS gateway unavailable"));
        var (db, dispatcher) = await CreateAsync(sender);
        var pending = await SeedPendingAsync(db, NotificationChannel.SMS);

        await dispatcher.DispatchAsync(pending.Id);

        var row = await db.Notifications.AsNoTracking().SingleAsync(n => n.Id == pending.Id);
        Assert.Equal(NotificationStatus.PendingRetry, row.Status);
        Assert.Equal(0, row.RetryCount);
        Assert.Equal(Now, row.NextRetryAt);
        Assert.Contains("SMS gateway unavailable", row.LastError);
        Assert.Null(row.SentAt);
    }

    [Fact]
    public async Task Channel_Outage_Does_Not_Affect_Other_Channels()
    {
        var failingSms = new FakeSender(NotificationChannel.SMS, new HttpRequestException("SMS gateway down"));
        var okEmail = new FakeSender(NotificationChannel.Email);
        var okPush = new FakeSender(NotificationChannel.Push);
        var (db, dispatcher) = await CreateAsync(failingSms, okEmail, okPush);

        var sms = await SeedPendingAsync(db, NotificationChannel.SMS);
        var email = await SeedPendingAsync(db, NotificationChannel.Email);
        var push = await SeedPendingAsync(db, NotificationChannel.Push);

        await dispatcher.DispatchAsync(sms.Id);
        await dispatcher.DispatchAsync(email.Id);
        await dispatcher.DispatchAsync(push.Id);

        var rows = await db.Notifications.AsNoTracking().ToListAsync();
        Assert.Equal(NotificationStatus.PendingRetry, rows.Single(n => n.Id == sms.Id).Status);
        Assert.Equal(NotificationStatus.Sent, rows.Single(n => n.Id == email.Id).Status);
        Assert.Equal(NotificationStatus.Sent, rows.Single(n => n.Id == push.Id).Status);
        Assert.Single(okEmail.Sent);
        Assert.Single(okPush.Sent);
        Assert.Empty(failingSms.Sent);
    }

    [Fact]
    public async Task Already_Sent_Notification_Is_Not_Dispatched_Again()
    {
        var sender = new FakeSender(NotificationChannel.Push);
        var (db, dispatcher) = await CreateAsync(sender);
        var pending = await SeedPendingAsync(db, NotificationChannel.Push);

        await dispatcher.DispatchAsync(pending.Id);
        await dispatcher.DispatchAsync(pending.Id);

        Assert.Single(sender.Sent);
    }

    [Fact]
    public async Task Missing_Sender_Marks_PendingRetry_Instead_Of_Throwing()
    {
        var (db, dispatcher) = await CreateAsync();
        var pending = await SeedPendingAsync(db, NotificationChannel.Email);

        await dispatcher.DispatchAsync(pending.Id);

        var row = await db.Notifications.AsNoTracking().SingleAsync(n => n.Id == pending.Id);
        Assert.Equal(NotificationStatus.PendingRetry, row.Status);
        Assert.Contains("No notification sender registered", row.LastError);
    }
}
