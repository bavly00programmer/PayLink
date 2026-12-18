using PayLink.Modules.FeesAndCommissions.Application.Contracts;
using PayLink.Modules.FeesAndCommissions.Domain.Commissions;
using PayLink.Modules.FeesAndCommissions.Domain.Fees;
using PayLink.Modules.FeesAndCommissions.Domain.Promotions;

namespace PayLink.Modules.FeesAndCommissions.Application.Services;

public sealed class FeesAndCommissionsService(
    ServiceFeeStrategyResolver strategies,
    IPromotionRepository promotions,
    IAgentCommissionRepository commissions,
    IAgentCommissionCreditPort walletCredit,
    TimeProvider timeProvider,
    FeesAndCommissionsOptions? options = null) : IFeesAndCommissionsService
{
    private readonly FeesAndCommissionsOptions _options = options ?? new FeesAndCommissionsOptions();
    public async Task<FeeQuote> CalculateFeeAsync(FeeCalculationRequest request, CancellationToken cancellationToken = default)
    {
        if (request.BillerServiceId <= 0) throw new ArgumentOutOfRangeException(nameof(request.BillerServiceId));
        if (request.BillAmount <= 0) throw new ArgumentOutOfRangeException(nameof(request.BillAmount));

        var at = request.At?.ToUniversalTime() ?? timeProvider.GetUtcNow();
        var promotion = await promotions.GetActiveAsync(request.BillerServiceId, at, cancellationToken);
        var fee = promotion is null ? strategies.Calculate(ToDomain(request.Category), request.BillAmount) : 0m;
        return new FeeQuote(request.BillAmount, fee, request.BillAmount + fee, promotion is not null, promotion?.Name);
    }

    public async Task<PromotionView> CreatePromotionAsync(PromotionRequest request, CancellationToken cancellationToken = default)
    {
        var promotion = Promotion.Create(request.BillerServiceId, request.Name, request.StartsAt, request.EndsAt);
        await promotions.AddAsync(promotion, cancellationToken);
        return ToView(promotion);
    }

    public Task<bool> DisablePromotionAsync(Guid promotionId, CancellationToken cancellationToken = default)
    {
        if (promotionId == Guid.Empty) throw new ArgumentException("Promotion ID is required.", nameof(promotionId));
        return promotions.DisableAsync(promotionId, cancellationToken);
    }

    public async Task<IReadOnlyList<PromotionView>> GetPromotionsAsync(int billerServiceId, CancellationToken cancellationToken = default)
    {
        if (billerServiceId <= 0) throw new ArgumentOutOfRangeException(nameof(billerServiceId));
        var items = await promotions.GetForBillerAsync(billerServiceId, cancellationToken);
        return items.Select(ToView).ToArray();
    }

    public async Task<AgentCommissionResult> ProcessAgentCommissionAsync(AgentCommissionRequest request, CancellationToken cancellationToken = default)
    {
        var now = timeProvider.GetUtcNow();
        var outcome = ToDomain(request.Outcome);
        var commission = await commissions.GetByPaymentReferenceAsync(request.PaymentReference, cancellationToken);
        if (commission is null)
        {
            commission = AgentCommission.Assess(request.PaymentReference, request.AgentId, request.ServiceFee, outcome, request.PromotionApplied, now, _options.AgentCommissionPercentage);
            try
            {
                await commissions.AddAsync(commission, cancellationToken);
            }
            catch (InvalidOperationException)
            {
                // Another request won the unique payment-reference insert; load its idempotent result.
                commission = await commissions.GetByPaymentReferenceAsync(request.PaymentReference, cancellationToken)
                    ?? throw new InvalidOperationException("The commission record was concurrently inserted but could not be reloaded.");
            }
        }
        else if (commission.Status is CommissionStatus.AwaitingOutcome or CommissionStatus.PendingCredit)
        {
            commission.Reassess(outcome, request.PromotionApplied, now, _options.AgentCommissionPercentage);
            await commissions.UpdateAsync(commission, cancellationToken);
        }

        if (commission.Status == CommissionStatus.PendingCredit)
        {
            await walletCredit.CreditAsync(commission.AgentId, commission.PaymentReference, commission.Amount, cancellationToken);
            commission.MarkCredited(timeProvider.GetUtcNow());
            await commissions.UpdateAsync(commission, cancellationToken);
        }

        return ToResult(commission);
    }

    public async Task<IReadOnlyList<AgentCommissionResult>> GetAgentCommissionsAsync(string agentId, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(agentId))
            throw new ArgumentException("Agent ID is required.", nameof(agentId));

        var items = await commissions.GetByAgentIdAsync(agentId.Trim(), cancellationToken);
        return items.Select(ToResult).ToArray();
    }

    private static FeeCategory ToDomain(FeeServiceCategory category) => category switch
    {
        FeeServiceCategory.Electricity => FeeCategory.Electricity,
        FeeServiceCategory.Water => FeeCategory.Water,
        FeeServiceCategory.MobileTopUp => FeeCategory.MobileTopUp,
        FeeServiceCategory.Internet => FeeCategory.Internet,
        _ => throw new ArgumentOutOfRangeException(nameof(category), category, "Unknown biller category.")
    };

    private static AgentPaymentOutcome ToDomain(CommissionPaymentOutcome outcome) => outcome switch
    {
        CommissionPaymentOutcome.Completed => AgentPaymentOutcome.Completed,
        CommissionPaymentOutcome.Failed => AgentPaymentOutcome.Failed,
        CommissionPaymentOutcome.Rejected => AgentPaymentOutcome.Rejected,
        CommissionPaymentOutcome.Unknown => AgentPaymentOutcome.Unknown,
        _ => throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown payment outcome.")
    };

    private static PromotionView ToView(Promotion promotion)
        => new(promotion.Id, promotion.BillerServiceId, promotion.Name, promotion.StartsAt, promotion.EndsAt, promotion.IsEnabled);

    private static AgentCommissionResult ToResult(AgentCommission commission)
        => new(commission.PaymentReference, commission.AgentId, commission.ServiceFee, commission.Amount,
            commission.Status switch
            {
                CommissionStatus.AwaitingOutcome => CommissionDecisionStatus.AwaitingOutcome,
                CommissionStatus.PendingCredit => CommissionDecisionStatus.PendingCredit,
                CommissionStatus.Credited => CommissionDecisionStatus.Credited,
                CommissionStatus.NotEligible => CommissionDecisionStatus.NotEligible,
                _ => throw new ArgumentOutOfRangeException(nameof(commission.Status))
            }, commission.DecisionReason, commission.UpdatedAt);
}
