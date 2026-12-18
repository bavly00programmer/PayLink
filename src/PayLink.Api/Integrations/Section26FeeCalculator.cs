using Microsoft.Extensions.Options;
using PayLink.BuildingBlocks.Contracts;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Domain.Billers;

namespace PayLink.Api.Integrations;

public sealed class FeePromotionOptions
{
    public const string SectionName = "FeesAndCommissions";

    public List<FeePromotionWindow> Promotions { get; init; } = [];
}

public sealed class FeePromotionWindow
{
    public string BillerCode { get; init; } = string.Empty;
    public DateTimeOffset StartUtc { get; init; }
    public DateTimeOffset EndUtc { get; init; }
}

public sealed class CategoryAndPromotionFeeCalculator(
    IBillerCatalogReader catalogReader,
    IOptions<FeePromotionOptions> promotionOptions,
    TimeProvider timeProvider) : IFeeCalculator
{
    public async ValueTask<decimal> CalculateFeeAsync(
        int billerServiceId,
        decimal billAmount,
        CancellationToken cancellationToken = default)
    {
        var service = await catalogReader.GetServiceByIdAsync(billerServiceId, cancellationToken)
            ?? throw new InvalidOperationException($"Biller service '{billerServiceId}' was not found.");

        if (HasActivePromotion(service.BillerCode))
        {
            return 0.00m;
        }

        return service.FeeCategory switch
        {
            ServiceFeeCategory.Electricity or ServiceFeeCategory.Water => 2.50m,
            ServiceFeeCategory.MobileTopUp => CalculateMobileTopUpFee(billAmount),
            ServiceFeeCategory.Internet => billAmount <= 200.00m ? 2.00m : 4.00m,
            _ => throw new ArgumentOutOfRangeException(nameof(service.FeeCategory), service.FeeCategory, "Unsupported fee category.")
        };
    }

    private bool HasActivePromotion(string billerCode)
    {
        var promotions = promotionOptions.Value.Promotions;
        if (promotions.Count == 0)
        {
            return false;
        }

        var now = timeProvider.GetUtcNow();
        return promotions.Any(p =>
            string.Equals(p.BillerCode, billerCode, StringComparison.OrdinalIgnoreCase) &&
            now >= p.StartUtc &&
            now <= p.EndUtc);
    }

    private static decimal CalculateMobileTopUpFee(decimal billAmount)
    {
        var percentageFee = Math.Round(billAmount * 0.015m, 2, MidpointRounding.AwayFromZero);
        return Math.Max(1.00m, percentageFee);
    }
}
