namespace PayLink.Modules.PaymentProcessing.Application.Payments;

public sealed class PaymentOptions
{
    public TimeSpan BillerTimeout { get; init; } = TimeSpan.FromSeconds(10);
}