using PayLink.Modules.Notifications.Domain.Notifications;

namespace PayLink.Modules.Notifications.Application.Notifications;

/// <summary>
/// Customer delivery targets for one customer. A channel is only notified
/// when its target is present (e.g. Email only when an address is known).
/// </summary>
public sealed record CustomerContact(string? PhoneNumber, string? Email, string? PushDeviceToken)
{
    public string? GetTarget(NotificationChannel channel) => channel switch
    {
        NotificationChannel.SMS => PhoneNumber,
        NotificationChannel.Email => Email,
        NotificationChannel.Push => PushDeviceToken,
        _ => null
    };

    public IReadOnlyList<(NotificationChannel Channel, string Recipient)> AvailableTargets
    {
        get
        {
            var targets = new List<(NotificationChannel, string)>();
            foreach (var channel in Enum.GetValues<NotificationChannel>())
            {
                var target = GetTarget(channel);
                if (!string.IsNullOrWhiteSpace(target))
                {
                    targets.Add((channel, target.Trim()));
                }
            }

            return targets;
        }
    }
}

/// <summary>
/// Port for resolving a customer's SMS/Email/Push targets. Accounts does not
/// expose contacts yet, so a simulated default is registered with TryAdd and
/// a real Accounts adapter can replace it later.
/// </summary>
public interface ICustomerContactProvider
{
    Task<CustomerContact?> GetContactAsync(string customerId, CancellationToken cancellationToken = default);
}

public sealed record NotificationMessage(
    NotificationChannel Channel,
    string Recipient,
    string Subject,
    string Message,
    string PaymentReference);

/// <summary>
/// One sender per delivery channel (SMS, Email, Push). Implementations are
/// infrastructure adapters; gateways are simulated by default and replaced
/// per channel downstream (issue 10 wires failure injection for outages).
/// </summary>
public interface INotificationChannelSender
{
    NotificationChannel Channel { get; }

    Task SendAsync(NotificationMessage message, CancellationToken cancellationToken = default);
}

public sealed record NotificationStatusItem(
    NotificationChannel Channel,
    NotificationStatus Status,
    DateTimeOffset CreatedAt,
    DateTimeOffset? UpdatedAt,
    DateTimeOffset? SentAt,
    DateTimeOffset? NextRetryAt);

/// <summary>
/// Read-only query port for fetching notification delivery statuses for a payment.
/// </summary>
public interface INotificationReader
{
    Task<IReadOnlyList<NotificationStatusItem>> GetByPaymentReferenceAsync(
        string paymentReference,
        CancellationToken cancellationToken = default);
}
