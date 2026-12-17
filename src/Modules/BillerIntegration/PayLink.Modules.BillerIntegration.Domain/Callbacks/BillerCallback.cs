namespace PayLink.Modules.BillerIntegration.Domain.Callbacks;

public enum BillerCallbackStatus
{
    Processing,
    Processed,
    Failed
}

public sealed class BillerCallback
{
    private BillerCallback() { }

    public Guid Id { get; private set; }
    public string BillerCode { get; private set; } = string.Empty;
    public string ExternalEventId { get; private set; } = string.Empty;
    public string PaymentReference { get; private set; } = string.Empty;
    public string Outcome { get; private set; } = string.Empty;
    public string? FailureReason { get; private set; }
    public string RawPayload { get; private set; } = string.Empty;
    public BillerCallbackStatus Status { get; private set; }
    public DateTimeOffset ReceivedAt { get; private set; }
    public DateTimeOffset? ProcessedAt { get; private set; }
    public string? LastError { get; private set; }

    public static BillerCallback CreateProcessing(
        string billerCode,
        string externalEventId,
        string paymentReference,
        string outcome,
        string? failureReason,
        string rawPayload,
        DateTimeOffset receivedAt)
    {
        if (string.IsNullOrWhiteSpace(billerCode))
            throw new ArgumentException("BillerCode is required.", nameof(billerCode));
        if (string.IsNullOrWhiteSpace(externalEventId))
            throw new ArgumentException("ExternalEventId is required.", nameof(externalEventId));
        if (string.IsNullOrWhiteSpace(paymentReference))
            throw new ArgumentException("PaymentReference is required.", nameof(paymentReference));

        return new BillerCallback
        {
            Id = Guid.NewGuid(),
            BillerCode = billerCode.Trim().ToUpperInvariant(),
            ExternalEventId = externalEventId.Trim(),
            PaymentReference = paymentReference.Trim(),
            Outcome = outcome,
            FailureReason = failureReason,
            RawPayload = rawPayload,
            Status = BillerCallbackStatus.Processing,
            ReceivedAt = receivedAt
        };
    }

    public void MarkProcessed(DateTimeOffset processedAt)
    {
        Status = BillerCallbackStatus.Processed;
        ProcessedAt = processedAt;
        LastError = null;
    }

    public void MarkFailed(string? error)
    {
        Status = BillerCallbackStatus.Failed;
        LastError = error is { Length: > 1024 } ? error[..1024] : error;
    }

    public void RetryProcessing(string outcome, string? failureReason, string rawPayload, DateTimeOffset receivedAt)
    {
        if (Status != BillerCallbackStatus.Failed)
            throw new InvalidOperationException($"Cannot retry callback in status '{Status}'.");

        Outcome = outcome;
        FailureReason = failureReason;
        RawPayload = rawPayload;
        ReceivedAt = receivedAt;
        Status = BillerCallbackStatus.Processing;
        LastError = null;
    }
}
