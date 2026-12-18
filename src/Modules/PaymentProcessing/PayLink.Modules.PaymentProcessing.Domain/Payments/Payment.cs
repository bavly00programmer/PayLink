using PayLink.Modules.PaymentProcessing.Domain.Payments.States;

namespace PayLink.Modules.PaymentProcessing.Domain.Payments;

public partial class Payment
{
    private readonly List<PaymentHistoryEntry> _history = new();
    private IPaymentState _state = new InitiatedState();

    private Payment() { }

    private Payment(DateTimeOffset createdAt)
    {
        _history.Add(new PaymentHistoryEntry(PaymentStatus.Initiated, createdAt));
    }

    public string Reference { get; private set; } = $"PAY-{Guid.NewGuid():N}";
    public string CustomerId { get; private set; } = "";
    public string IdempotencyKey { get; private set; } = "";
    public int BillerServiceId { get; private set; }
    public string? AgentId { get; private set; }
    public bool PromotionApplied { get; private set; }
    public string? FailureReason { get; private set; }
    public decimal BillAmount { get; private set; }
    public decimal FeeAmount { get; private set; }
    public decimal TotalAmount => BillAmount + FeeAmount;
    public PaymentStatus Status => _state.Status;

    /// <summary>Every status the payment has been through, oldest first (the payment_history trail).</summary>
    public IReadOnlyList<PaymentHistoryEntry> History => _history.AsReadOnly();

    public static Payment Create(string customerId, string idempotencyKey, int billerServiceId, decimal billAmount, decimal feeAmount, string? agentId = null, bool promotionApplied = false, DateTimeOffset? createdAt = null)
    {
        if (billAmount <= 0)
            throw new ArgumentException("Amount must be positive");

        return new Payment(createdAt ?? DateTimeOffset.UtcNow)
        {
            CustomerId = customerId,
            IdempotencyKey = idempotencyKey,
            BillerServiceId = billerServiceId,
            BillAmount = billAmount,
            FeeAmount = feeAmount,
            AgentId = string.IsNullOrWhiteSpace(agentId) ? null : agentId.Trim(),
            PromotionApplied = promotionApplied
        };
    }

    public void HoldFunds() => Apply(_state.HoldFunds());
    public void Reject() => Apply(_state.Reject());
    public void SendToBiller() => Apply(_state.SendToBiller());
    public void Complete() => Apply(_state.Complete());
    public void Fail() => Apply(_state.Fail());
    public void MarkUnknown() => Apply(_state.MarkUnknown());
    public void Refund() => Apply(_state.Refund());
    public void SetFailureReason(string? reason) => FailureReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();

    // If the transition throws, Apply is never reached, so invalid transitions leave no history.
    private void Apply(IPaymentState next)
    {
        _state = next;
        _history.Add(new PaymentHistoryEntry(next.Status, DateTimeOffset.UtcNow));
    }
}
