namespace PayLink.Modules.FeesAndCommissions.Domain.Fees;

public sealed class FeesAndCommissionsOptions
{
    public const string SectionName = "FeesAndCommissions";

    public decimal ElectricityFixedFee { get; init; } = 2.50m;
    public decimal WaterFixedFee { get; init; } = 2.50m;
    public decimal MobileTopUpPercentage { get; init; } = 0.015m;
    public decimal MobileTopUpMinimumFee { get; init; } = 1.00m;
    public decimal InternetTierThreshold { get; init; } = 200.00m;
    public decimal InternetLowTierFee { get; init; } = 2.00m;
    public decimal InternetHighTierFee { get; init; } = 4.00m;
    public decimal AgentCommissionPercentage { get; init; } = 0.40m;
}

public interface IServiceFeeStrategy
{
    FeeCategory Category { get; }
    decimal Calculate(decimal billAmount);
}

internal static class FeeValidation
{
    public static void EnsurePositiveBillAmount(decimal amount)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount), "Bill amount must be positive.");
    }
}

public sealed class ElectricityFeeStrategy(FeesAndCommissionsOptions? options = null) : IServiceFeeStrategy
{
    private readonly FeesAndCommissionsOptions _options = options ?? new FeesAndCommissionsOptions();
    public FeeCategory Category => FeeCategory.Electricity;

    public decimal Calculate(decimal billAmount)
    {
        FeeValidation.EnsurePositiveBillAmount(billAmount);
        return _options.ElectricityFixedFee;
    }
}

public sealed class WaterFeeStrategy(FeesAndCommissionsOptions? options = null) : IServiceFeeStrategy
{
    private readonly FeesAndCommissionsOptions _options = options ?? new FeesAndCommissionsOptions();
    public FeeCategory Category => FeeCategory.Water;

    public decimal Calculate(decimal billAmount)
    {
        FeeValidation.EnsurePositiveBillAmount(billAmount);
        return _options.WaterFixedFee;
    }
}

public sealed class MobileTopUpFeeStrategy(FeesAndCommissionsOptions? options = null) : IServiceFeeStrategy
{
    private readonly FeesAndCommissionsOptions _options = options ?? new FeesAndCommissionsOptions();
    public FeeCategory Category => FeeCategory.MobileTopUp;

    public decimal Calculate(decimal billAmount)
    {
        FeeValidation.EnsurePositiveBillAmount(billAmount);
        return decimal.Round(
            Math.Max(billAmount * _options.MobileTopUpPercentage, _options.MobileTopUpMinimumFee),
            2,
            MidpointRounding.AwayFromZero);
    }
}

public sealed class InternetFeeStrategy(FeesAndCommissionsOptions? options = null) : IServiceFeeStrategy
{
    private readonly FeesAndCommissionsOptions _options = options ?? new FeesAndCommissionsOptions();
    public FeeCategory Category => FeeCategory.Internet;

    public decimal Calculate(decimal billAmount)
    {
        FeeValidation.EnsurePositiveBillAmount(billAmount);
        return billAmount <= _options.InternetTierThreshold
            ? _options.InternetLowTierFee
            : _options.InternetHighTierFee;
    }
}

public sealed class ServiceFeeStrategyResolver(IEnumerable<IServiceFeeStrategy> strategies)
{
    private readonly IReadOnlyDictionary<FeeCategory, IServiceFeeStrategy> _strategies = strategies.ToDictionary(x => x.Category);

    public decimal Calculate(FeeCategory category, decimal billAmount)
        => _strategies.TryGetValue(category, out var strategy)
            ? strategy.Calculate(billAmount)
            : throw new ArgumentOutOfRangeException(nameof(category), category, "No fee strategy is registered for this category.");
}
