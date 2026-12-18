namespace PayLink.Modules.PaymentProcessing.Application.Payments;

public sealed record InitiatePaymentCommand(
    string CustomerId,
    string IdempotencyKey,
    int BillerServiceId,
    decimal BillAmount,
    decimal FeeAmount,
    IReadOnlyDictionary<string, string>? CustomerInput = null,
    string? AgentId = null,
    bool PromotionApplied = false);
