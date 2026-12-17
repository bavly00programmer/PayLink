using PayLink.Modules.FeesAndCommissions.Application.Contracts;

namespace PayLink.Modules.PaymentProcessing.Application.Payments;

public sealed record InitiatePaymentCommand(
    string CustomerId,
    string IdempotencyKey,
    int BillerServiceId,
    decimal BillAmount,
    decimal FeeAmount,
    FeeServiceCategory Category = FeeServiceCategory.Electricity,
    string? AgentId = null);
