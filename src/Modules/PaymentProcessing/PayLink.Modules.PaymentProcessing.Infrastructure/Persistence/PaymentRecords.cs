using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

public sealed class PaymentRecord
{
    public Guid Id { get; set; }
    public string Reference { get; set; } = "";
    public string CustomerId { get; set; } = "";
    public string IdempotencyKey { get; set; } = "";
    public int BillerServiceId { get; set; }
    public string? AgentId { get; set; }
    public bool PromotionApplied { get; set; }
    public string? FailureReason { get; set; }
    public decimal BillAmount { get; set; }
    public decimal FeeAmount { get; set; }
    public PaymentStatus Status { get; set; }
    public DateTimeOffset CreatedAt { get; set; }
    public List<PaymentHistoryRecord> History { get; set; } = new();
}

public sealed class PaymentHistoryRecord
{
    public long Id { get; set; }
    public Guid PaymentId { get; set; }
    public PaymentStatus Status { get; set; }
    public DateTimeOffset OccurredAt { get; set; }
}
