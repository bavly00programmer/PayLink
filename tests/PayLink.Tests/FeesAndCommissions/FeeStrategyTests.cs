using PayLink.Modules.FeesAndCommissions.Domain.Fees;

namespace PayLink.Tests.FeesAndCommissions;

public sealed class FeeStrategyTests
{
    private readonly ServiceFeeStrategyResolver _strategies = new(
    [
        new ElectricityFeeStrategy(),
        new WaterFeeStrategy(),
        new MobileTopUpFeeStrategy(),
        new InternetFeeStrategy()
    ]);

    [Theory]
    [InlineData(FeeCategory.Electricity, 350, 2.5)]
    [InlineData(FeeCategory.Water, 7, 2.5)]
    [InlineData(FeeCategory.MobileTopUp, 50, 1)]
    [InlineData(FeeCategory.MobileTopUp, 200, 3)]
    [InlineData(FeeCategory.MobileTopUp, 333, 5)]
    [InlineData(FeeCategory.Internet, 200, 2)]
    [InlineData(FeeCategory.Internet, 200.01, 4)]
    public void Calculates_fee_using_the_selected_strategy(FeeCategory category, decimal amount, decimal expected)
        => Assert.Equal(expected, _strategies.Calculate(category, amount));

    [Theory]
    [InlineData(FeeCategory.Electricity)]
    [InlineData(FeeCategory.Water)]
    [InlineData(FeeCategory.MobileTopUp)]
    [InlineData(FeeCategory.Internet)]
    public void Rejects_zero_or_negative_bill_amount(FeeCategory category)
        => Assert.Throws<ArgumentOutOfRangeException>(() => _strategies.Calculate(category, 0m));
}
