namespace PayLink.Modules.PaymentProcessing.Domain.Payments;

public class Payment
{
    public string CustomerId { get; private set; } = "";
    public string IdempotencyKey { get; private set; } = "";
    public int BillerServiceId { get; private set; }
    public decimal BillAmount { get; private set; }
    public decimal FeeAmount { get; private set; }
    public decimal TotalAmount => BillAmount + FeeAmount;
    public PaymentStatus Status { get; private set; } = PaymentStatus.Initiated;

    public static Payment Create(string customerId, string idempotencyKey,
                                 int billerServiceId, decimal billAmount, decimal feeAmount)
    {
        if (billAmount <= 0) throw new ArgumentException("Amount must be positive");
        return new Payment
        {
            CustomerId = customerId,
            IdempotencyKey = idempotencyKey,
            BillerServiceId = billerServiceId,
            BillAmount = billAmount,
            FeeAmount = feeAmount
        };
    }

    public void HoldFunds() => throw new NotImplementedException();
    public void Reject() => throw new NotImplementedException();
    public void SendToBiller() => throw new NotImplementedException();
    public void Complete() => throw new NotImplementedException();
    public void Fail() => throw new NotImplementedException();
    public void MarkUnknown() => throw new NotImplementedException();
    public void Refund() => throw new NotImplementedException();
}