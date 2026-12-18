using Microsoft.Extensions.Options;
using PayLink.BuildingBlocks.Contracts;
using PayLink.Modules.BillerCatalog.Application.Catalog;
using PayLink.Modules.BillerCatalog.Domain.Billers;
using PayLink.Modules.FeesAndCommissions.Domain.Fees;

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
    TimeProvider timeProvider,
    IOptions<FeesAndCommissionsOptions>? feeOptions = null) : IFeeCalculator
{
    private readonly FeesAndCommissionsOptions _feeOptions = feeOptions?.Value ?? new FeesAndCommissionsOptions();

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
            ServiceFeeCategory.Electricity => _feeOptions.ElectricityFixedFee,
            ServiceFeeCategory.Water => _feeOptions.WaterFixedFee,
            ServiceFeeCategory.MobileTopUp => CalculateMobileTopUpFee(billAmount),
            ServiceFeeCategory.Internet => billAmount <= _feeOptions.InternetTierThreshold
                ? _feeOptions.InternetLowTierFee
                : _feeOptions.InternetHighTierFee,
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

    private decimal CalculateMobileTopUpFee(decimal billAmount)
    {
        var percentageFee = Math.Round(billAmount * _feeOptions.MobileTopUpPercentage, 2, MidpointRounding.AwayFromZero);
        return Math.Max(_feeOptions.MobileTopUpMinimumFee, percentageFee);
    }
}
