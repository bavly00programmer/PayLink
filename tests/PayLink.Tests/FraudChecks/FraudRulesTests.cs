using PayLink.Modules.FraudChecks.Domain.Rules;

namespace PayLink.Tests.FraudChecks;

public sealed class FraudRulesTests
{
    private static readonly FraudOptions Options = new();

    private static FraudCheckContext Ctx(decimal amount = 100m, bool verified = false,
        decimal todayTotal = 0m, int lastMinute = 0, bool blocked = false)
        => new("cust-1", amount, verified, todayTotal, lastMinute, blocked);

    private static FraudRule BuildChain()
    {
        var first = new BlockedAccountRule();
        first.SetNext(new AmountLimitsRule(Options))
             .SetNext(new DailyLimitRule(Options))
             .SetNext(new VelocityRule(Options));
        return first;
    }

    [Fact]
    public void Blocked_Account_Fails()
        => Assert.False(new BlockedAccountRule().Check(Ctx(blocked: true)).Passed);

    [Fact]
    public void Active_Account_Passes()
        => Assert.True(new BlockedAccountRule().Check(Ctx()).Passed);

    [Theory]
    [InlineData(4)]
    [InlineData(10001)]
    public void Amount_Outside_Limits_Fails(int amount)
        => Assert.False(new AmountLimitsRule(Options).Check(Ctx(amount: amount)).Passed);

    [Theory]
    [InlineData(5)]
    [InlineData(10000)]
    public void Amount_On_The_Limits_Passes(int amount)
        => Assert.True(new AmountLimitsRule(Options).Check(Ctx(amount: amount)).Passed);

    [Fact]
    public void Basic_Account_Over_Daily_Limit_Fails()
        => Assert.False(new DailyLimitRule(Options).Check(Ctx(amount: 200m, todayTotal: 4900m)).Passed);

    [Fact]
    public void Verified_Account_Has_Higher_Daily_Limit()
        => Assert.True(new DailyLimitRule(Options).Check(Ctx(amount: 200m, verified: true, todayTotal: 4900m)).Passed);

    [Fact]
    public void Exactly_At_Daily_Limit_Passes()
        => Assert.True(new DailyLimitRule(Options).Check(Ctx(amount: 100m, todayTotal: 4900m)).Passed);

    [Fact]
    public void Five_Payments_In_A_Minute_Passes()
        => Assert.True(new VelocityRule(Options).Check(Ctx(lastMinute: 5)).Passed);

    [Fact]
    public void More_Than_Five_Payments_In_A_Minute_Fails()
        => Assert.False(new VelocityRule(Options).Check(Ctx(lastMinute: 6)).Passed);

    [Fact]
    public void Chain_Stops_At_First_Failing_Rule()
    {
        // الحساب blocked والمبلغ كمان غلط: الـ reason لازم يبقى بتاع أول rule
        var expected = new BlockedAccountRule().Check(Ctx(blocked: true)).Reason;
        var result = BuildChain().Check(Ctx(amount: 1m, blocked: true));

        Assert.False(result.Passed);
        Assert.Equal(expected, result.Reason);
    }

    [Fact]
    public void Chain_Passes_When_All_Rules_Pass()
        => Assert.True(BuildChain().Check(Ctx()).Passed);
}
