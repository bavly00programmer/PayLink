namespace PayLink.Modules.FeesAndCommissions.Domain.Commissions;

public enum AgentPaymentOutcome
{
    Completed,
    Failed,
    Rejected,
    Unknown
}

public enum CommissionStatus
{
    AwaitingOutcome,
    PendingCredit,
    Credited,
    NotEligible
}

public sealed class AgentCommission
{
    private AgentCommission() { }

    public Guid Id { get; private set; }
    public string PaymentReference { get; private set; } = string.Empty;
    public string AgentId { get; private set; } = string.Empty;
    public decimal ServiceFee { get; private set; }
    public decimal Amount { get; private set; }
    public CommissionStatus Status { get; private set; }
    public string? DecisionReason { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static AgentCommission Assess(
        string paymentReference,
        string agentId,
        decimal serviceFee,
        AgentPaymentOutcome outcome,
        bool promotionApplied,
        DateTimeOffset now,
        decimal commissionPercentage = 0.40m)
    {
        if (string.IsNullOrWhiteSpace(paymentReference)) throw new ArgumentException("Payment reference is required.", nameof(paymentReference));
        if (string.IsNullOrWhiteSpace(agentId)) throw new ArgumentException("Agent ID is required.", nameof(agentId));
        if (serviceFee < 0) throw new ArgumentOutOfRangeException(nameof(serviceFee));
        if (commissionPercentage < 0) throw new ArgumentOutOfRangeException(nameof(commissionPercentage));

        var amount = outcome == AgentPaymentOutcome.Completed && !promotionApplied && serviceFee > 0
            ? decimal.Round(serviceFee * commissionPercentage, 2, MidpointRounding.AwayFromZero)
            : 0m;
        var status = amount > 0 ? CommissionStatus.PendingCredit
            : outcome == AgentPaymentOutcome.Unknown ? CommissionStatus.AwaitingOutcome
            : CommissionStatus.NotEligible;
        var reason = amount > 0 ? null
            : outcome != AgentPaymentOutcome.Completed ? $"Payment outcome is {outcome}."
            : promotionApplied || serviceFee == 0 ? "Promotion waived the service fee; no commission is due."
            : "No commission is due.";

        return new AgentCommission
        {
            Id = Guid.NewGuid(),
            PaymentReference = paymentReference,
            AgentId = agentId,
            ServiceFee = serviceFee,
            Amount = amount,
            Status = status,
            DecisionReason = reason,
            UpdatedAt = now.ToUniversalTime()
        };
    }

    public void Reassess(AgentPaymentOutcome outcome, bool promotionApplied, DateTimeOffset now, decimal commissionPercentage = 0.40m)
    {
        if (Status is CommissionStatus.Credited or CommissionStatus.NotEligible) return;
        var reassessed = Assess(PaymentReference, AgentId, ServiceFee, outcome, promotionApplied, now, commissionPercentage);
        Amount = reassessed.Amount;
        Status = reassessed.Status;
        DecisionReason = reassessed.DecisionReason;
        UpdatedAt = reassessed.UpdatedAt;
    }

    public void MarkCredited(DateTimeOffset now)
    {
        if (Status != CommissionStatus.PendingCredit) throw new InvalidOperationException("Only a pending commission can be credited.");
        Status = CommissionStatus.Credited;
        UpdatedAt = now.ToUniversalTime();
    }
}
