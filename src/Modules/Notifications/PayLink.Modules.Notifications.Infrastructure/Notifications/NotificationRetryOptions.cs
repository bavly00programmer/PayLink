namespace PayLink.Modules.Notifications.Infrastructure.Notifications;

public sealed class NotificationRetryOptions
{
    public const string SectionName = "Notifications:Retry";

    private static readonly TimeSpan[] DefaultRetryIntervals =
    [
        TimeSpan.FromSeconds(5),
        TimeSpan.FromSeconds(15),
        TimeSpan.FromSeconds(30)
    ];

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);

    // Leave empty by default so configuration binding replaces rather than appends to defaults.
    public TimeSpan[] RetryIntervals { get; set; } = [];

    public TimeSpan GetEffectivePollInterval() =>
        PollInterval > TimeSpan.Zero ? PollInterval : TimeSpan.FromSeconds(5);

    public IReadOnlyList<TimeSpan> GetEffectiveRetryIntervals() =>
        RetryIntervals is { Length: > 0 } ? RetryIntervals : DefaultRetryIntervals;
}
