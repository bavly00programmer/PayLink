using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using PayLink.BuildingBlocks.Contracts;
using PayLink.BuildingBlocks.InProcess;
using PayLink.Modules.Reconciliation.Application.Reconciliation;

namespace PayLink.Modules.Reconciliation.Infrastructure;

public sealed class SettlementObserver(InProcessEventBus bus, IServiceScopeFactory scopes,
    ILogger<SettlementObserver> logger) : BackgroundService
{
    private readonly CancellationTokenSource _subscription = new();
    private readonly SemaphoreSlim _processing = new(1, 1);
    private IAsyncEnumerable<IIntegrationEvent>? _events;

    public override Task StartAsync(CancellationToken cancellationToken)
    {
        _events = bus.ReadAllAsync(_subscription.Token);
        return base.StartAsync(cancellationToken);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        _subscription.Cancel();
        await base.StopAsync(cancellationToken);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var recovery = RecoverPendingAsync(stoppingToken);
        try
        {
            await foreach (var message in (_events ?? bus.ReadAllAsync(stoppingToken)).WithCancellation(stoppingToken))
            {
                if (message is SettlementFileSubmittedIntegrationEvent submitted)
                    await ProcessAsync(submitted.JobId, stoppingToken);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested || _subscription.IsCancellationRequested) { }
        catch (Exception ex)
        {
            logger.LogError(ex, "Settlement event subscription stopped.");
        }
        finally { await recovery; }
    }

    private async Task RecoverPendingAsync(CancellationToken cancellationToken)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        do
        {
            try
            {
                await using var scope = scopes.CreateAsyncScope();
                var jobs = scope.ServiceProvider.GetRequiredService<ISettlementJobRepository>();
                foreach (var id in await jobs.PendingAsync(cancellationToken)) await ProcessAsync(id, cancellationToken);
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { return; }
            catch (Exception ex) { logger.LogError(ex, "Could not recover pending settlement jobs."); }
        } while (await timer.WaitForNextTickAsync(cancellationToken));
    }

    private async Task ProcessAsync(Guid id, CancellationToken cancellationToken)
    {
        await _processing.WaitAsync(cancellationToken);
        try
        {
            await using var scope = scopes.CreateAsyncScope();
            await scope.ServiceProvider.GetRequiredService<SettlementJobProcessor>().ProcessAsync(id, cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested) { throw; }
        catch (Exception ex)
        {
            logger.LogError(ex, "Settlement job {JobId} remains pending for recovery.", id);
        }
        finally { _processing.Release(); }
    }
}
