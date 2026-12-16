namespace PayLink.BuildingBlocks.Contracts;

public interface IIntegrationEvent { DateTimeOffset OccurredAt { get; } }
public interface IIntegrationEventPublisher { ValueTask PublishAsync<T>(T message, CancellationToken cancellationToken = default) where T : IIntegrationEvent; }
public interface IIntegrationEventHandler<in T> where T : IIntegrationEvent { ValueTask HandleAsync(T message, CancellationToken cancellationToken = default); }
