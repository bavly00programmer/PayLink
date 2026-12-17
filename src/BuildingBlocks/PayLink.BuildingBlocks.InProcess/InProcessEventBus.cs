using System.Collections.Concurrent;
using System.Runtime.CompilerServices;
using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using PayLink.BuildingBlocks.Contracts;

namespace PayLink.BuildingBlocks.InProcess;

public sealed class InProcessEventBus : IIntegrationEventPublisher
{
    private readonly ConcurrentDictionary<long, Channel<IIntegrationEvent>> _subscribers = new();
    private long _nextSubscriberId;

    public ValueTask PublishAsync<T>(T message, CancellationToken cancellationToken = default) where T : IIntegrationEvent
    {
        ArgumentNullException.ThrowIfNull(message);
        if (cancellationToken.IsCancellationRequested)
        {
            return ValueTask.FromCanceled(cancellationToken);
        }

        foreach (var (_, channel) in _subscribers)
        {
            channel.Writer.TryWrite(message);
        }

        return ValueTask.CompletedTask;
    }

    public IAsyncEnumerable<IIntegrationEvent> ReadAllAsync(CancellationToken cancellationToken = default)
    {
        var subscriberId = Interlocked.Increment(ref _nextSubscriberId);
        var channel = Channel.CreateUnbounded<IIntegrationEvent>(new UnboundedChannelOptions
        {
            SingleReader = true,
            SingleWriter = false
        });

        _subscribers[subscriberId] = channel;
        var registration = cancellationToken.Register(() => Unsubscribe(subscriberId, channel));
        return ReadSubscriberAsync(subscriberId, channel, registration, cancellationToken);
    }

    private async IAsyncEnumerable<IIntegrationEvent> ReadSubscriberAsync(
        long subscriberId,
        Channel<IIntegrationEvent> channel,
        CancellationTokenRegistration registration,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        try
        {
            await foreach (var message in channel.Reader.ReadAllAsync(cancellationToken).ConfigureAwait(false))
            {
                yield return message;
            }
        }
        finally
        {
            await registration.DisposeAsync().ConfigureAwait(false);
            Unsubscribe(subscriberId, channel);
        }
    }

    private void Unsubscribe(long subscriberId, Channel<IIntegrationEvent> channel)
    {
        if (_subscribers.TryRemove(subscriberId, out _))
        {
            channel.Writer.TryComplete();
        }
    }
}

public static class DependencyInjection
{
    public static IServiceCollection AddInProcessEventBus(this IServiceCollection services)
    {
        services.AddSingleton<InProcessEventBus>();
        services.AddSingleton<IIntegrationEventPublisher>(sp => sp.GetRequiredService<InProcessEventBus>());
        return services;
    }
}
