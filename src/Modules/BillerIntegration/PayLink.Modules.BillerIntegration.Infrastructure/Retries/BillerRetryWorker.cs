using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace PayLink.Modules.BillerIntegration.Infrastructure.Retries;

public sealed class BillerRetryWorker(
    IServiceScopeFactory scopeFactory,
    IOptions<BillerRetryOptions> options,
    ILogger<BillerRetryWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var scope = scopeFactory.CreateAsyncScope();
                var processor = scope.ServiceProvider.GetRequiredService<BillerRetryProcessor>();
                await processor.ProcessDueJobsAsync(stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                logger.LogError(ex, "Unhandled error while processing due biller retry jobs.");
            }

            var pollInterval = options.Value.PollInterval > TimeSpan.Zero
                ? options.Value.PollInterval
                : TimeSpan.FromSeconds(5);

            try
            {
                await Task.Delay(pollInterval, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }
}
