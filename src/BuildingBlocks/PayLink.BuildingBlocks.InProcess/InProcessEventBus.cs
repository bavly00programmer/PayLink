using System.Threading.Channels;
using Microsoft.Extensions.DependencyInjection;
using PayLink.BuildingBlocks.Contracts;

namespace PayLink.BuildingBlocks.InProcess;

public sealed class InProcessEventBus : IIntegrationEventPublisher
{
    private readonly Channel<IIntegrationEvent> _channel = Channel.CreateBounded<IIntegrationEvent>(256);
    public ValueTask PublishAsync<T>(T message, CancellationToken cancellationToken = default) where T : IIntegrationEvent
        => _channel.Writer.WriteAsync(message, cancellationToken);
    public IAsyncEnumerable<IIntegrationEvent> ReadAllAsync(CancellationToken cancellationToken = default)
        => _channel.Reader.ReadAllAsync(cancellationToken);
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
