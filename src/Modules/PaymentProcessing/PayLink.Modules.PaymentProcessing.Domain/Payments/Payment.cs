using PayLink.Modules.PaymentProcessing.Domain.Payments.States;

namespace PayLink.Modules.PaymentProcessing.Domain.Payments;

public class Payment
{
    private IPaymentState _state = new InitiatedState();

    public string Reference { get; private set; } = $"PAY-{Guid.NewGuid():N}";
    public string CustomerId { get; private set; } = "";
    public string IdempotencyKey { get; private set; } = "";
    public int BillerServiceId { get; private set; }
    public decimal BillAmount { get; private set; }
    public decimal FeeAmount { get; private set; }
    public decimal TotalAmount => BillAmount + FeeAmount;
    public PaymentStatus Status => _state.Status;

    public IReadOnlyList<PaymentHistoryEntry> History => Array.Empty<PaymentHistoryEntry>(); // skeleton: Red

    public static Payment Create(string customerId, string idempotencyKey, int billerServiceId, decimal billAmount, decimal feeAmount)
    {
        if (billAmount <= 0)
            throw new ArgumentException("Amount must be positive");

        return new Payment
        {
            CustomerId = customerId,
            IdempotencyKey = idempotencyKey,
            BillerServiceId = billerServiceId,
            BillAmount = billAmount,
            FeeAmount = feeAmount
        };
    }

    public void HoldFunds() => _state = _state.HoldFunds();
    public void Reject() => _state = _state.Reject();
    public void SendToBiller() => _state = _state.SendToBiller();
    public void Complete() => _state = _state.Complete();
    public void Fail() => _state = _state.Fail();
    public void MarkUnknown() => _state = _state.MarkUnknown();
    public void Refund() => _state = _state.Refund();
}