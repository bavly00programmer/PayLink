namespace PayLink.Modules.PaymentProcessing.Application.Payments;

public sealed class ConcurrentPaymentUpdateException(string reference)
    : Exception($"Concurrent update detected for payment '{reference}'.")
{
    public string PaymentReference { get; } = reference;
}
