using PayLink.Modules.PaymentProcessing.Domain.Payments.States;

namespace PayLink.Modules.PaymentProcessing.Domain.Payments;

public partial class Payment
{
    /// <summary>Rebuilds a payment that was stored earlier, in the exact status it was saved with.</summary>
    public static Payment Restore(
        string reference,
        string customerId,
        string idempotencyKey,
        int billerServiceId,
        decimal billAmount,
        decimal feeAmount,
        PaymentStatus status,
        IEnumerable<PaymentHistoryEntry> history,
        string? agentId = null,
        bool promotionApplied = false,
        string? failureReason = null)
    {
        var payment = new Payment
        {
            Reference = reference,
            CustomerId = customerId,
            IdempotencyKey = idempotencyKey,
            BillerServiceId = billerServiceId,
            BillAmount = billAmount,
            FeeAmount = feeAmount,
            AgentId = agentId,
            PromotionApplied = promotionApplied,
            FailureReason = failureReason
        };

        payment._state = StateFor(status);
        payment._history.Clear();
        payment._history.AddRange(history);
        return payment;
    }

    private static IPaymentState StateFor(PaymentStatus status) => status switch
    {
        PaymentStatus.Initiated => new InitiatedState(),
        PaymentStatus.FundsHeld => new FundsHeldState(),
        PaymentStatus.SentToBiller => new SentToBillerState(),
        PaymentStatus.Completed => new CompletedState(),
        PaymentStatus.Failed => new FailedState(),
        PaymentStatus.Unknown => new UnknownState(),
        PaymentStatus.Rejected => new RejectedState(),
        PaymentStatus.Refunded => new RefundedState(),
        _ => throw new ArgumentOutOfRangeException(nameof(status), status, "Unknown payment status")
    };
}
