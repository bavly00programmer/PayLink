namespace PayLink.Modules.PaymentProcessing.Domain.Payments;

public enum PaymentStatus
{
    Initiated,
    FundsHeld,
    SentToBiller,
    Completed,
    Failed,
    Unknown,
    Rejected,
    Refunded
}