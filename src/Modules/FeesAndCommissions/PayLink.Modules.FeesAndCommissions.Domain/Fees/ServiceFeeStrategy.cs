namespace PayLink.Modules.FeesAndCommissions.Domain.Fees;

public interface IServiceFeeStrategy
{
    FeeCategory Category { get; }
    decimal Calculate(decimal billAmount);
}

public sealed class ElectricityFeeStrategy : IServiceFeeStrategy
{
    public FeeCategory Category => FeeCategory.Electricity;
    public decimal Calculate(decimal billAmount) => ValidateAndReturn(billAmount, 2.50m);

    private static decimal ValidateAndReturn(decimal amount, decimal fee)
    {
        if (amount <= 0) throw new ArgumentOutOfRangeException(nameof(amount), "Bill amount must be positive.");
        return fee;
    }
}

public sealed class WaterFeeStrategy : IServiceFeeStrategy
{
    public FeeCategory Category => FeeCategory.Water;
    public decimal Calculate(decimal billAmount)
    {
        if (billAmount <= 0) throw new ArgumentOutOfRangeException(nameof(billAmount), "Bill amount must be positive.");
        return 2.50m;
    }
}

public sealed class MobileTopUpFeeStrategy : IServiceFeeStrategy
{
    public FeeCategory Category => FeeCategory.MobileTopUp;
    public decimal Calculate(decimal billAmount)
    {
        if (billAmount <= 0) throw new ArgumentOutOfRangeException(nameof(billAmount), "Bill amount must be positive.");
        return decimal.Round(Math.Max(billAmount * 0.015m, 1.00m), 2, MidpointRounding.AwayFromZero);
    }
}

public sealed class InternetFeeStrategy : IServiceFeeStrategy
{
    public FeeCategory Category => FeeCategory.Internet;
    public decimal Calculate(decimal billAmount)
    {
        if (billAmount <= 0) throw new ArgumentOutOfRangeException(nameof(billAmount), "Bill amount must be positive.");
        return billAmount <= 200.00m ? 2.00m : 4.00m;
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
