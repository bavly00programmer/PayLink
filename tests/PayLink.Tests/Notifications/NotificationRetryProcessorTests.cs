using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using PayLink.Modules.Notifications.Application.Notifications;
using PayLink.Modules.Notifications.Domain.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Persistence;

namespace PayLink.Tests.Notifications;

public sealed class NotificationRetryProcessorTests
{
    private sealed class MutableTimeProvider(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class ScriptedSender(
        NotificationChannel channel,
        Func<int, Exception?>? failureForAttempt = null) : INotificationChannelSender
    {
        private int _attempts;
        private readonly List<NotificationMessage> _sent = [];

        public NotificationChannel Channel => channel;
        public int Attempts => _attempts;
        public IReadOnlyList<NotificationMessage> Sent => _sent;

        public Task SendAsync(NotificationMessage message, CancellationToken cancellationToken = default)
        {
            var attempt = Interlocked.Increment(ref _attempts);
            var failure = failureForAttempt?.Invoke(attempt);
            if (failure is not null)
            {
                throw failure;
            }

            _sent.Add(message);
            return Task.CompletedTask;
        }
    }

    private sealed class RecordingLogger<T> : ILogger<T>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = [];

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(
            LogLevel logLevel,
            EventId eventId,
            TState state,
            Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            Entries.Add((logLevel, formatter(state, exception)));
        }
    }

    private static async Task<(
        NotificationsDbContext Db,
        NotificationRetryProcessor Processor,
        MutableTimeProvider Clock,
        RecordingLogger<NotificationDispatcher> DispatcherLogger)> CreateAsync(
        TimeSpan[]? retryIntervals = null,
        params INotificationChannelSender[] senders)
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var dbOptions = new DbContextOptionsBuilder<NotificationsDbContext>()
            .UseSqlite(connection)
            .Options;

        var db = new NotificationsDbContext(dbOptions);
        await db.Database.EnsureCreatedAsync();

        var clock = new MutableTimeProvider(new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero));
        var dispatcherLogger = new RecordingLogger<NotificationDispatcher>();
        var dispatcher = new NotificationDispatcher(db, senders, clock, dispatcherLogger);

        var retryOptions = Options.Create(new NotificationRetryOptions
        {
            PollInterval = TimeSpan.FromMilliseconds(20),
            RetryIntervals = retryIntervals ?? [TimeSpan.FromSeconds(5), TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20)]
        });

        var processor = new NotificationRetryProcessor(
            db,
            dispatcher,
            clock,
            retryOptions,
            new RecordingLogger<NotificationRetryProcessor>());

        return (db, processor, clock, dispatcherLogger);
    }

    private static async Task<Notification> SeedPendingRetryAsync(
        NotificationsDbContext db,
        NotificationChannel channel,
        DateTimeOffset nextRetryAt,
        string reference = "PAY-PROC-1")
    {
        var notification = Notification.CreatePending(
            reference,
            "customer-1",
            billerServiceId: 1,
            channel,
            recipient: "target-1",
            subject: "Payment completed",
            message: "Payment completed. Reference: " + reference,
            createdAt: nextRetryAt.AddMinutes(-1));
        notification.MarkPendingRetry(nextRetryAt.AddSeconds(-1), nextRetryAt, "Initial failure");
        db.Notifications.Add(notification);
        await db.SaveChangesAsync();
        return notification;
    }

    [Fact]
    public async Task ProcessDueRetriesAsync_Skips_Future_Rows_And_Recovers_Transient_Failure()
    {
        // Fails on retry 1, succeeds on retry 2
        var smsSender = new ScriptedSender(
            NotificationChannel.SMS,
            attempt => attempt == 1 ? new HttpRequestException("Temporary outage") : null);

        var (db, processor, clock, _) = await CreateAsync(
            [TimeSpan.FromSeconds(10), TimeSpan.FromSeconds(20)],
            smsSender);

        var due = await SeedPendingRetryAsync(db, NotificationChannel.SMS, clock.Now, "PAY-DUE");
        var future = await SeedPendingRetryAsync(db, NotificationChannel.SMS, clock.Now.AddMinutes(5), "PAY-FUTURE");

        // Retry 1: due is retried and fails; future is skipped
        var processed1 = await processor.ProcessDueRetriesAsync();
        Assert.Equal(1, processed1);

        var dueAfter1 = await db.Notifications.AsNoTracking().SingleAsync(n => n.Id == due.Id);
        Assert.Equal(NotificationStatus.PendingRetry, dueAfter1.Status);
        Assert.Equal(1, dueAfter1.RetryCount);
        Assert.Equal(clock.Now.AddSeconds(10), dueAfter1.NextRetryAt);

        var futureAfter1 = await db.Notifications.AsNoTracking().SingleAsync(n => n.Id == future.Id);
        Assert.Equal(0, futureAfter1.RetryCount);

        // Before backoff elapses, due is not retried again
        clock.Now = clock.Now.AddSeconds(5);
        Assert.Equal(0, await processor.ProcessDueRetriesAsync());

        // Once backoff elapses, retry 2 succeeds -> Sent
        clock.Now = clock.Now.AddSeconds(5);
        Assert.Equal(1, await processor.ProcessDueRetriesAsync());

        var dueAfter2 = await db.Notifications.AsNoTracking().SingleAsync(n => n.Id == due.Id);
        Assert.Equal(NotificationStatus.Sent, dueAfter2.Status);
        Assert.Equal(clock.Now, dueAfter2.SentAt);
        Assert.Null(dueAfter2.LastError);
        Assert.Single(smsSender.Sent);
    }

    [Fact]
    public async Task ProcessDueRetriesAsync_Marks_Undelivered_After_Three_Retries_Logs_Error_And_Isolates_Other_Channels()
    {
        var failingSms = new ScriptedSender(
            NotificationChannel.SMS,
            _ => new HttpRequestException("SMS down"));
        var okPush = new ScriptedSender(NotificationChannel.Push);

        var (db, processor, clock, dispatcherLogger) = await CreateAsync(
            [TimeSpan.FromSeconds(1), TimeSpan.FromSeconds(2), TimeSpan.FromSeconds(4)],
            failingSms,
            okPush);

        var sms = await SeedPendingRetryAsync(db, NotificationChannel.SMS, clock.Now, "PAY-ISO");
        var push = await SeedPendingRetryAsync(db, NotificationChannel.Push, clock.Now, "PAY-ISO");

        // Retry 1: SMS fails (1), Push succeeds immediately
        await processor.ProcessDueRetriesAsync();
        var pushRow = await db.Notifications.AsNoTracking().SingleAsync(n => n.Id == push.Id);
        Assert.Equal(NotificationStatus.Sent, pushRow.Status);
        Assert.Single(okPush.Sent);

        // Retry 2: SMS fails (2)
        clock.Now = clock.Now.AddSeconds(1);
        await processor.ProcessDueRetriesAsync();

        // Retry 3: SMS fails (3) -> Undelivered
        clock.Now = clock.Now.AddSeconds(2);
        await processor.ProcessDueRetriesAsync();

        var smsRow = await db.Notifications.AsNoTracking().SingleAsync(n => n.Id == sms.Id);
        Assert.Equal(NotificationStatus.Undelivered, smsRow.Status);
        Assert.Equal(3, smsRow.RetryCount);
        Assert.Null(smsRow.NextRetryAt);
        Assert.Equal(3, failingSms.Attempts);

        // Operational warning/error log emitted when marked Undelivered
        Assert.Contains(
            dispatcherLogger.Entries,
            e => e.Level >= LogLevel.Warning && e.Message.Contains("Undelivered", StringComparison.OrdinalIgnoreCase));

        // Further polls do not retry Undelivered notifications
        clock.Now = clock.Now.AddMinutes(10);
        Assert.Equal(0, await processor.ProcessDueRetriesAsync());
        Assert.Equal(3, failingSms.Attempts);
    }
}
