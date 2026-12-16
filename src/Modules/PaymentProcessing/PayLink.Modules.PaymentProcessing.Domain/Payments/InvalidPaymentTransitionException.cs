namespace PayLink.Modules.PaymentProcessing.Domain.Payments;

public sealed class InvalidPaymentTransitionException(PaymentStatus from, string action)
    : Exception($"Cannot {action} from {from}");