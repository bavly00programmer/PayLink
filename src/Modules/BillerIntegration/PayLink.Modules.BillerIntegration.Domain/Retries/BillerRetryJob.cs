using System.Text.Json;

namespace PayLink.Modules.BillerIntegration.Domain.Retries;

public enum BillerRetryJobStatus
{
    Pending,
    Resolved,
    Exhausted
}

public sealed class BillerRetryJob
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private BillerRetryJob() { }

    public Guid Id { get; private set; }
    public string PaymentReference { get; private set; } = string.Empty;
    public string BillerCode { get; private set; } = string.Empty;
    public string CustomerInputJson { get; private set; } = "{}";
    public int AttemptCount { get; private set; }
    public DateTimeOffset NextAttemptAt { get; private set; }
    public BillerRetryJobStatus Status { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }
    public string? LastError { get; private set; }

    public static BillerRetryJob Create(
        string paymentReference,
        string billerCode,
        IReadOnlyDictionary<string, string>? customerInput,
        DateTimeOffset nextAttemptAt,
        DateTimeOffset createdAt)
    {
        if (string.IsNullOrWhiteSpace(paymentReference))
            throw new ArgumentException("PaymentReference is required.", nameof(paymentReference));
        if (string.IsNullOrWhiteSpace(billerCode))
            throw new ArgumentException("BillerCode is required.", nameof(billerCode));

        var normalizedInput = customerInput is null
            ? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, string>(customerInput, StringComparer.OrdinalIgnoreCase);

        return new BillerRetryJob
        {
            Id = Guid.NewGuid(),
            PaymentReference = paymentReference.Trim(),
            BillerCode = billerCode.Trim().ToUpperInvariant(),
            CustomerInputJson = JsonSerializer.Serialize(normalizedInput, JsonOptions),
            AttemptCount = 0,
            NextAttemptAt = nextAttemptAt.ToUniversalTime(),
            Status = BillerRetryJobStatus.Pending,
            CreatedAt = createdAt.ToUniversalTime()
        };
    }

    public IReadOnlyDictionary<string, string> GetCustomerInput()
    {
        if (string.IsNullOrWhiteSpace(CustomerInputJson))
            return new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        return JsonSerializer.Deserialize<Dictionary<string, string>>(CustomerInputJson, JsonOptions)
            ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    }

    public void MarkResolved(DateTimeOffset resolvedAt)
    {
        if (Status != BillerRetryJobStatus.Pending)
            return;

        Status = BillerRetryJobStatus.Resolved;
        UpdatedAt = resolvedAt.ToUniversalTime();
        LastError = null;
    }

    public void RecordFailedAttempt(
        DateTimeOffset attemptedAt,
        IReadOnlyList<TimeSpan> retryIntervals,
        string? error)
    {
        if (Status != BillerRetryJobStatus.Pending)
            return;

        AttemptCount++;
        UpdatedAt = attemptedAt.ToUniversalTime();
        LastError = error is { Length: > 1024 } ? error[..1024] : error;

        if (AttemptCount >= retryIntervals.Count)
        {
            Status = BillerRetryJobStatus.Exhausted;
            return;
        }

        NextAttemptAt = attemptedAt.ToUniversalTime().Add(retryIntervals[AttemptCount]);
    }
}
