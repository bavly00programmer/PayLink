namespace PayLink.Modules.PaymentProcessing.Domain.Payments;

public enum RefundRequestStatus { PendingApproval, Approved, Rejected }

public sealed class RefundRequest
{
    private RefundRequest() { }
    public Guid Id { get; private set; }
    public string PaymentReference { get; private set; } = string.Empty;
    public string CustomerId { get; private set; } = string.Empty;
    public decimal Amount { get; private set; }
    public string DisputeReason { get; private set; } = string.Empty;
    public RefundRequestStatus Status { get; private set; }
    public DateTimeOffset RequestedAtUtc { get; private set; }
    public string? ApprovedBy { get; private set; }
    public string? ApprovalRationale { get; private set; }
    public DateTimeOffset? ApprovedAtUtc { get; private set; }
    public string? RejectedBy { get; private set; }
    public string? RejectionRationale { get; private set; }
    public DateTimeOffset? RejectedAtUtc { get; private set; }

    public static RefundRequest Create(string paymentReference, string customerId, decimal amount,
        string reason, DateTimeOffset requestedAtUtc)
    {
        if (string.IsNullOrWhiteSpace(paymentReference)) throw new ArgumentException("Payment reference is required.", nameof(paymentReference));
        if (string.IsNullOrWhiteSpace(customerId)) throw new ArgumentException("Customer id is required.", nameof(customerId));
        if (amount <= 0m) throw new ArgumentOutOfRangeException(nameof(amount));
        if (string.IsNullOrWhiteSpace(reason)) throw new ArgumentException("Dispute reason is required.", nameof(reason));
        return new RefundRequest
        {
            Id = Guid.NewGuid(),
            PaymentReference = paymentReference.Trim(),
            CustomerId = customerId.Trim(),
            Amount = decimal.Round(amount, 2, MidpointRounding.ToEven),
            DisputeReason = reason.Trim(),
            Status = RefundRequestStatus.PendingApproval,
            RequestedAtUtc = requestedAtUtc.ToUniversalTime()
        };
    }

    public void Approve(string supportEmployeeId, string rationale, DateTimeOffset approvedAtUtc)
    {
        if (Status != RefundRequestStatus.PendingApproval) throw new InvalidOperationException("Only pending refund requests can be approved.");
        if (string.IsNullOrWhiteSpace(supportEmployeeId)) throw new ArgumentException("Approver id is required.", nameof(supportEmployeeId));
        if (string.IsNullOrWhiteSpace(rationale)) throw new ArgumentException("Approval rationale is required.", nameof(rationale));
        Status = RefundRequestStatus.Approved;
        ApprovedBy = supportEmployeeId.Trim();
        ApprovalRationale = rationale.Trim();
        ApprovedAtUtc = approvedAtUtc.ToUniversalTime();
    }

    public void Reject(string supportEmployeeId, string rationale, DateTimeOffset rejectedAtUtc)
    {
        if (Status != RefundRequestStatus.PendingApproval) throw new InvalidOperationException("Only pending refund requests can be rejected.");
        if (string.IsNullOrWhiteSpace(supportEmployeeId)) throw new ArgumentException("Reviewer id is required.", nameof(supportEmployeeId));
        if (string.IsNullOrWhiteSpace(rationale)) throw new ArgumentException("Rejection rationale is required.", nameof(rationale));
        Status = RefundRequestStatus.Rejected;
        RejectedBy = supportEmployeeId.Trim();
        RejectionRationale = rationale.Trim();
        RejectedAtUtc = rejectedAtUtc.ToUniversalTime();
    }
}
