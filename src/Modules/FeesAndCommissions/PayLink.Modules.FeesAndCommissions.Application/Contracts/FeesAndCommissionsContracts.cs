using PayLink.Modules.FeesAndCommissions.Domain.Commissions;
using PayLink.Modules.FeesAndCommissions.Domain.Promotions;

namespace PayLink.Modules.FeesAndCommissions.Application.Contracts;

public enum FeeServiceCategory { Electricity, Water, MobileTopUp, Internet }
public enum CommissionPaymentOutcome { Completed, Failed, Rejected, Unknown }
public enum CommissionDecisionStatus { AwaitingOutcome, PendingCredit, Credited, NotEligible }

public sealed record FeeCalculationRequest(int BillerServiceId, FeeServiceCategory Category, decimal BillAmount, DateTimeOffset? At = null);
public sealed record FeeQuote(decimal BillAmount, decimal ServiceFee, decimal TotalAmount, bool PromotionApplied, string? PromotionName);
public sealed record PromotionRequest(int BillerServiceId, string Name, DateTimeOffset StartsAt, DateTimeOffset EndsAt);
public sealed record PromotionView(Guid Id, int BillerServiceId, string Name, DateTimeOffset StartsAt, DateTimeOffset EndsAt, bool IsEnabled);
public sealed record AgentCommissionRequest(string AgentId, string PaymentReference, decimal ServiceFee, CommissionPaymentOutcome Outcome, bool PromotionApplied);
public sealed record AgentCommissionResult(string PaymentReference, string AgentId, decimal ServiceFee, decimal Amount, CommissionDecisionStatus Status, string? DecisionReason, DateTimeOffset UpdatedAt);

public interface IFeesAndCommissionsService
{
    Task<FeeQuote> CalculateFeeAsync(FeeCalculationRequest request, CancellationToken cancellationToken = default);
    Task<PromotionView> CreatePromotionAsync(PromotionRequest request, CancellationToken cancellationToken = default);
    Task<bool> DisablePromotionAsync(Guid promotionId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<PromotionView>> GetPromotionsAsync(int billerServiceId, CancellationToken cancellationToken = default);
    Task<AgentCommissionResult> ProcessAgentCommissionAsync(AgentCommissionRequest request, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AgentCommissionResult>> GetAgentCommissionsAsync(string agentId, CancellationToken cancellationToken = default);
}

public interface IPromotionRepository
{
    Task<Promotion?> GetActiveAsync(int billerServiceId, DateTimeOffset at, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Promotion>> GetForBillerAsync(int billerServiceId, CancellationToken cancellationToken = default);
    Task AddAsync(Promotion promotion, CancellationToken cancellationToken = default);
    Task<bool> DisableAsync(Guid promotionId, CancellationToken cancellationToken = default);
}

public interface IAgentCommissionRepository
{
    Task<AgentCommission?> GetByPaymentReferenceAsync(string paymentReference, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<AgentCommission>> GetByAgentIdAsync(string agentId, CancellationToken cancellationToken = default);
    Task AddAsync(AgentCommission commission, CancellationToken cancellationToken = default);
    Task UpdateAsync(AgentCommission commission, CancellationToken cancellationToken = default);
}

public interface IAgentCommissionAnalyticsReader
{
    Task<decimal> GetCreditedTotalAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken = default);
}

/// <summary>
/// Credits the agent's wallet. Implementations must be idempotent by payment reference,
/// because a process can stop after the credit succeeds but before its commission record is marked Credited.
/// </summary>
public interface IAgentCommissionCreditPort
{
    Task CreditAsync(string agentId, string paymentReference, decimal amount, CancellationToken cancellationToken = default);
}
