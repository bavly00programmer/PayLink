using Microsoft.AspNetCore.Authorization;
using PayLink.Modules.FeesAndCommissions.Application.Contracts;
using PayLink.Modules.PaymentProcessing.Application.Payments;

namespace PayLink.Api.Endpoints;

public sealed record BillerDailyAnalytics(int BillerServiceId, int PaymentCount, int FailureCount,
    decimal FailureRate, IReadOnlyDictionary<string, int> FailuresByStatus);
public sealed record FinancialAnalytics(DateOnly From, DateOnly To, int PaymentCount,
    decimal GrossPaymentVolume, decimal FeeRevenue, decimal AgentCommissions, decimal FailureRate,
    IReadOnlyList<BillerDailyAnalytics> ByBiller);

public static class FinancialAnalyticsEndpoints
{
    public static IEndpointRouteBuilder MapPayLinkFinancialAnalytics(this IEndpointRouteBuilder endpoints)
    {
        endpoints.MapGet("/admin/analytics/financial", async (
            DateOnly from, DateOnly to, IReconciliationPaymentReader payments,
            IAgentCommissionAnalyticsReader commissions, CancellationToken cancellationToken) =>
        {
            if (to < from) return Results.BadRequest(new { message = "The 'to' date must be on or after 'from'." });
            var start = new DateTimeOffset(from.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
            var end = new DateTimeOffset(to.AddDays(1).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
            var rows = await payments.GetForReconciliationAsync(start, end, cancellationToken);
            var byBiller = rows.GroupBy(x => x.BillerServiceId).OrderBy(x => x.Key).Select(group =>
            {
                var failures = group.Where(x => x.Status is "Failed" or "Rejected" or "Unknown")
                    .GroupBy(x => CategorizeFailure(x.FailureReason, x.Status))
                    .ToDictionary(x => x.Key, x => x.Count());
                var failureCount = failures.Values.Sum();
                return new BillerDailyAnalytics(group.Key, group.Count(), failureCount,
                    group.Count() == 0 ? 0m : (decimal)failureCount / group.Count(), failures);
            }).ToArray();
            var completed = rows.Where(x => x.Status == "Completed").ToArray();
            var failedCount = rows.Count(x => x.Status is "Failed" or "Rejected" or "Unknown");
            var commissionTotal = await commissions.GetCreditedTotalAsync(start, end, cancellationToken);
            return Results.Ok(new FinancialAnalytics(from, to, completed.Length,
                completed.Sum(x => x.TotalAmount), completed.Sum(x => x.FeeAmount), commissionTotal,
                rows.Count == 0 ? 0m : (decimal)failedCount / rows.Count, byBiller));
        })
        .WithName("GetFinancialAnalytics")
        .RequireAuthorization(policy => policy.RequireRole("Admin"));

        return endpoints;
    }

    private static string CategorizeFailure(string? reason, string status)
    {
        if (string.IsNullOrWhiteSpace(reason)) return status;
        var value = reason.Trim();
        if (value.Contains("timeout", StringComparison.OrdinalIgnoreCase)) return "Timeout";
        if (value.Contains("format", StringComparison.OrdinalIgnoreCase) || value.Contains("invalid input", StringComparison.OrdinalIgnoreCase)) return "FormatError";
        if (value.Contains("refus", StringComparison.OrdinalIgnoreCase) || value.Contains("reject", StringComparison.OrdinalIgnoreCase)) return "BillerRefusal";
        return value.Length <= 80 ? value : value[..80];
    }
}
