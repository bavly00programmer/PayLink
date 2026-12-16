namespace PayLink.Modules.PaymentProcessing.Domain.Payments;

public sealed record PaymentHistoryEntry(PaymentStatus Status, DateTimeOffset OccurredAt);