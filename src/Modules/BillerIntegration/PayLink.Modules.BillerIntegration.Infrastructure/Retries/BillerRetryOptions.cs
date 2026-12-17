namespace PayLink.Modules.BillerIntegration.Infrastructure.Retries;

public sealed class BillerRetryOptions
{
    public const string SectionName = "BillerIntegration:Retry";

    private static readonly TimeSpan[] DefaultRetryIntervals =
    [
        TimeSpan.FromMinutes(1),
        TimeSpan.FromMinutes(5),
        TimeSpan.FromMinutes(15)
    ];

    public TimeSpan PollInterval { get; set; } = TimeSpan.FromSeconds(5);

    // Leave empty by default so configuration binding replaces rather than appends to defaults.
    public TimeSpan[] RetryIntervals { get; set; } = [];

    public IReadOnlyList<TimeSpan> GetEffectiveRetryIntervals() =>
        RetryIntervals is { Length: > 0 } ? RetryIntervals : DefaultRetryIntervals;
}
