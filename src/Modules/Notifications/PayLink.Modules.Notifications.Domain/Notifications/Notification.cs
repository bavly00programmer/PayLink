namespace PayLink.Modules.Notifications.Domain.Notifications;

public enum NotificationChannel
{
    SMS,
    Email,
    Push
}

public enum NotificationStatus
{
    Pending,
    PendingRetry,
    Sent,
    Undelivered
}

public sealed class Notification
{
    private Notification() { }

    public Guid Id { get; private set; }
    public string PaymentReference { get; private set; } = string.Empty;
    public string CustomerId { get; private set; } = string.Empty;
    public int BillerServiceId { get; private set; }
    public NotificationChannel Channel { get; private set; }
    public string Recipient { get; private set; } = string.Empty;
    public string Subject { get; private set; } = string.Empty;
    public string Message { get; private set; } = string.Empty;
    public NotificationStatus Status { get; private set; }
    public int RetryCount { get; private set; }
    public DateTimeOffset? NextRetryAt { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset? UpdatedAt { get; private set; }
    public string? LastError { get; private set; }

    public static Notification CreatePending(
        string paymentReference,
        string customerId,
        int billerServiceId,
        NotificationChannel channel,
        string recipient,
        string subject,
        string message,
        DateTimeOffset createdAt)
    {
        if (string.IsNullOrWhiteSpace(paymentReference))
            throw new ArgumentException("PaymentReference is required.", nameof(paymentReference));
        if (string.IsNullOrWhiteSpace(customerId))
            throw new ArgumentException("CustomerId is required.", nameof(customerId));
        if (string.IsNullOrWhiteSpace(recipient))
            throw new ArgumentException("Recipient is required.", nameof(recipient));
        if (string.IsNullOrWhiteSpace(subject))
            throw new ArgumentException("Subject is required.", nameof(subject));
        if (string.IsNullOrWhiteSpace(message))
            throw new ArgumentException("Message is required.", nameof(message));

        return new Notification
        {
            Id = Guid.NewGuid(),
            PaymentReference = paymentReference.Trim(),
            CustomerId = customerId.Trim(),
            BillerServiceId = billerServiceId,
            Channel = channel,
            Recipient = recipient.Trim(),
            Subject = subject.Trim(),
            Message = message.Trim(),
            Status = NotificationStatus.Pending,
            RetryCount = 0,
            CreatedAt = createdAt.ToUniversalTime()
        };
    }

    public void MarkSent(DateTimeOffset sentAt)
    {
        if (Status is NotificationStatus.Sent or NotificationStatus.Undelivered)
            return;

        Status = NotificationStatus.Sent;
        SentAt = sentAt.ToUniversalTime();
        UpdatedAt = sentAt.ToUniversalTime();
        NextRetryAt = null;
        LastError = null;
    }

    /// <summary>
    /// Records a failed delivery attempt without consuming a retry: the initial
    /// dispatch failure leaves <see cref="RetryCount"/> at 0 (issue 10 owns the
    /// 1 + 3 retry accounting).
    /// </summary>
    public void MarkPendingRetry(DateTimeOffset attemptedAt, DateTimeOffset? nextRetryAt, string? error)
    {
        if (Status is NotificationStatus.Sent or NotificationStatus.Undelivered)
            return;

        Status = NotificationStatus.PendingRetry;
        NextRetryAt = nextRetryAt?.ToUniversalTime();
        UpdatedAt = attemptedAt.ToUniversalTime();
        LastError = TruncateError(error);
    }

    public const int MaxRetryAttempts = 3;

    /// <summary>
    /// Records a failed retry attempt on a <see cref="NotificationStatus.PendingRetry"/>
    /// notification. Enforces 1 initial attempt + up to <paramref name="maxRetries"/> retries:
    /// exhausting retries transitions the notification to <see cref="NotificationStatus.Undelivered"/>.
    /// </summary>
    public void RecordRetryFailure(
        DateTimeOffset attemptedAt,
        IReadOnlyList<TimeSpan> retryDelays,
        string? error,
        int maxRetries = MaxRetryAttempts)
    {
        if (Status != NotificationStatus.PendingRetry)
            return;

        RetryCount++;
        UpdatedAt = attemptedAt.ToUniversalTime();
        LastError = TruncateError(error);

        if (RetryCount >= maxRetries)
        {
            Status = NotificationStatus.Undelivered;
            NextRetryAt = null;
            return;
        }

        var delay = retryDelays.Count > 0
            ? retryDelays[Math.Min(RetryCount - 1, retryDelays.Count - 1)]
            : TimeSpan.Zero;

        Status = NotificationStatus.PendingRetry;
        NextRetryAt = attemptedAt.ToUniversalTime().Add(delay > TimeSpan.Zero ? delay : TimeSpan.Zero);
    }

    private static string? TruncateError(string? error) =>
        error is { Length: > 1024 } ? error[..1024] : error;
}
