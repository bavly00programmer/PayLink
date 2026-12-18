using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PayLink.BuildingBlocks.Contracts;
using PayLink.BuildingBlocks.InProcess;
using PayLink.Modules.Notifications.Domain.Notifications;
using PayLink.Modules.Notifications.Infrastructure.Persistence;

namespace PayLink.Modules.Notifications.Infrastructure.Notifications;

/// <summary>
/// Hosted Observer subscriber for payment outcome events.
///
/// The event-bus subscription is registered synchronously in
/// <see cref="StartAsync"/> — on the host's startup thread, before
/// <see cref="ExecuteAsync"/> is scheduled — so events published immediately
/// after boot are buffered by the bus instead of lost. The consume loop only
/// performs fast database insertion of per-channel <c>Pending</c> rows and
/// enqueues their IDs; a separate dispatch loop owns all external channel
/// I/O, so a slow gateway can never stall event consumption (and never
/// blocks the payment publisher either way). On startup the observer also
/// re-enqueues any persisted <c>Pending</c> rows (e.g. after a crash between
/// insert and enqueue), and dispatch runs concurrently per notification so
/// one slow channel cannot head-of-line block the others.
/// </summary>
public sealed class PaymentNotificationObserver(
    IServiceScopeFactory scopeFactory,
    InProcessEventBus eventBus,
    NotificationDispatchQueue dispatchQueue,
    ILogger<PaymentNotificationObserver> logger) : BackgroundService
{
    private readonly CancellationTokenSource _subscriptionCts = new();
    private IAsyncEnumerable<IIntegrationEvent>? _events;

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        // Synchronous subscription registration on the startup thread.
        _events = eventBus.ReadAllAsync(_subscriptionCts.Token);
        return base.StartAsync(cancellationToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _subscriptionCts.Cancel();
        await base.StopAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var events = _events ?? eventBus.ReadAllAsync(stoppingToken);

        var dispatchLoop = DispatchLoopAsync(stoppingToken);
        try
        {
            await EnqueuePersistedPendingAsync(stoppingToken).ConfigureAwait(false);

            await foreach (var integrationEvent in events.WithCancellation(stoppingToken).ConfigureAwait(false))
            {
                try
                {
                    var createdIds = integrationEvent switch
                    {
                        PaymentCompletedIntegrationEvent completed => await RecordAsync(
                            (service, ct) => service.HandleCompletedAsync(completed, ct),
                            stoppingToken),
                        PaymentFailedIntegrationEvent failed => await RecordAsync(
                            (service, ct) => service.HandleFailedAsync(failed, ct),
                            stoppingToken),
                        RefundCreditedIntegrationEvent refund => await RecordAsync(
                            (service, ct) => service.HandleRefundCreditedAsync(refund, ct),
                            stoppingToken),
                        _ => []
                    };

                    foreach (var id in createdIds)
                    {
                        dispatchQueue.Enqueue(id);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    // One bad event must not kill the subscriber: log and move
                    // on to the next event.
                    logger.LogError(
                        ex,
                        "Failed to record notification for {EventType}.",
                        integrationEvent.GetType().Name);
                }
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host shutting down.
        }
        finally
        {
            try
            {
                await dispatchLoop.ConfigureAwait(false);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                // Host shutting down.
            }
        }
    }

    private async Task<IReadOnlyList<Guid>> RecordAsync(
        Func<NotificationEventService, CancellationToken, Task<IReadOnlyList<Domain.Notifications.Notification>>> record,
        CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var service = scope.ServiceProvider.GetRequiredService<NotificationEventService>();
        var created = await record(service, cancellationToken);
        return created.Select(n => n.Id).ToList();
    }

    /// <summary>
    /// Re-enqueues rows persisted as <c>Pending</c> before this process
    /// started (crash between insert and enqueue, or dispatch in flight at
    /// shutdown). Without this they would strand forever: the issue-10 retry
    /// worker polls <c>PendingRetry</c>, not <c>Pending</c>.
    /// </summary>
    private async Task EnqueuePersistedPendingAsync(CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<NotificationsDbContext>();
            var pendingIds = await db.Notifications
                .AsNoTracking()
                .Where(n => n.Status == NotificationStatus.Pending)
                .Select(n => n.Id)
                .ToListAsync(stoppingToken)
                .ConfigureAwait(false);

            foreach (var id in pendingIds)
            {
                dispatchQueue.Enqueue(id);
            }

            if (pendingIds.Count > 0)
            {
                logger.LogInformation(
                    "Re-enqueued {Count} persisted Pending notification(s) for dispatch on startup.",
                    pendingIds.Count);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host shutting down.
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to re-enqueue persisted Pending notifications on startup.");
        }
    }

    private async Task DispatchLoopAsync(CancellationToken stoppingToken)
    {
        var inFlight = new HashSet<Task>();
        var inFlightGate = new object();

        try
        {
            await foreach (var notificationId in dispatchQueue.ReadAllAsync(stoppingToken).ConfigureAwait(false))
            {
                // Concurrent per notification: a slow SMS gateway must not
                // head-of-line block Email/Push dispatches queued behind it.
                var task = DispatchInScopeAsync(notificationId, stoppingToken);
                lock (inFlightGate)
                {
                    inFlight.Add(task);
                }

                _ = task.ContinueWith(
                    completed =>
                    {
                        lock (inFlightGate)
                        {
                            inFlight.Remove(completed);
                        }

                        if (completed.IsFaulted)
                        {
                            logger.LogError(
                                completed.Exception,
                                "Failed to dispatch notification {NotificationId}.",
                                notificationId);
                        }
                    },
                    CancellationToken.None,
                    TaskContinuationOptions.ExecuteSynchronously,
                    TaskScheduler.Default);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host shutting down.
        }
        finally
        {
            Task[] remaining;
            lock (inFlightGate)
            {
                remaining = [.. inFlight];
            }

            try
            {
                await Task.WhenAll(remaining).ConfigureAwait(false);
            }
            catch
            {
                // Individual dispatch failures are logged in DispatchInScopeAsync;
                // shutdown cancellation surfaces here and is expected.
            }
        }
    }

    private async Task DispatchInScopeAsync(Guid notificationId, CancellationToken stoppingToken)
    {
        try
        {
            await using var scope = scopeFactory.CreateAsyncScope();
            var dispatcher = scope.ServiceProvider.GetRequiredService<NotificationDispatcher>();
            await dispatcher.DispatchAsync(notificationId, stoppingToken).ConfigureAwait(false);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host shutting down.
        }
        catch (Exception ex)
        {
            // Sender failures are handled inside the dispatcher (they become
            // PendingRetry); an exception escaping it is an infrastructure
            // failure (e.g. transient database contention on SaveChanges).
            // The row is still Pending, so re-enqueue it for another attempt
            // instead of stranding it until the next process startup.
            logger.LogError(
                ex,
                "Failed to dispatch notification {NotificationId}; will retry dispatch.",
                notificationId);
            _ = ReenqueueAfterDelayAsync(notificationId, stoppingToken);
        }
    }

    private async Task ReenqueueAfterDelayAsync(Guid notificationId, CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250), stoppingToken).ConfigureAwait(false);
            dispatchQueue.Enqueue(notificationId);
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Host shutting down; the startup sweep picks the row up next boot.
        }
    }
}
