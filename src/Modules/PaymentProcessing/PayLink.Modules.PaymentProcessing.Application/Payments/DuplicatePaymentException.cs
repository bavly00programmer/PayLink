namespace PayLink.Modules.PaymentProcessing.Application.Payments;

public sealed class DuplicatePaymentException(string customerId, string idempotencyKey)
    : Exception($"A payment already exists for customer '{customerId}' and idempotency key '{idempotencyKey}'.");
