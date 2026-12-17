using System.Threading.Channels;

namespace PayLink.Modules.Notifications.Infrastructure.Notifications;

/// <summary>
/// Hands persisted notification IDs from the event-consuming loop to the
/// dispatch loop, so gateway I/O never runs inside the event-bus loop.
/// </summary>
public sealed class NotificationDispatchQueue
{
    private readonly Channel<Guid> _channel = Channel.CreateUnbounded<Guid>(new UnboundedChannelOptions
    {
        SingleReader = true,
        SingleWriter = false
    });

    public void Enqueue(Guid notificationId) => _channel.Writer.TryWrite(notificationId);

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken cancellationToken = default)
        => _channel.Reader.ReadAllAsync(cancellationToken);
}
