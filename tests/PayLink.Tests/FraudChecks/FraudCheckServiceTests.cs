using PayLink.Modules.FraudChecks.Application;
using PayLink.Modules.FraudChecks.Domain.Rules;

namespace PayLink.Tests.FraudChecks;

public sealed class FraudCheckServiceTests
{
    private static FraudCheckService NewService() => new(new FraudOptions());

    private static FraudCheckContext Ctx(
        decimal amount = 100m,
        bool isVerified = false,
        decimal todayTotal = 0m,
        int paymentsInLastMinute = 0,
        bool isBlocked = false)
        => new("cust-1", amount, isVerified, todayTotal, paymentsInLastMinute, isBlocked);

    [Fact]
    public void Valid_Payment_Passes_All_Rules()
    {
        var result = NewService().Check(Ctx());

        Assert.True(result.Passed);
    }

    [Fact]
    public void Blocked_Account_Is_Rejected()
    {
        var result = NewService().Check(Ctx(isBlocked: true));

        Assert.False(result.Passed);
    }

    [Fact]
    public void Amount_Below_Minimum_Is_Rejected()
    {
        var result = NewService().Check(Ctx(amount: 1m));

        Assert.False(result.Passed);
    }

    [Fact]
    public void Basic_Account_Over_Daily_Limit_Is_Rejected()
    {
        var result = NewService().Check(Ctx(amount: 100m, todayTotal: 4950m));

        Assert.False(result.Passed);
    }

    [Fact]
    public void Too_Many_Payments_In_The_Last_Minute_Is_Rejected()
    {
        var result = NewService().Check(Ctx(paymentsInLastMinute: 6));

        Assert.False(result.Passed);
    }
}