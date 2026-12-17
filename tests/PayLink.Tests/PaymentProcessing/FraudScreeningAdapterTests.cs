using PayLink.Modules.FraudChecks.Application;
using PayLink.Modules.FraudChecks.Domain.Rules;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure.Fraud;

namespace PayLink.Tests.PaymentProcessing;

public sealed class FraudScreeningAdapterTests
{
    private sealed class FakeProfiles(bool isVerified = false, bool isBlocked = false) : ICustomerRiskProfileProvider
    {
        public Task<CustomerRiskProfile> GetAsync(string customerId, CancellationToken cancellationToken = default)
            => Task.FromResult(new CustomerRiskProfile(isVerified, isBlocked));
    }

    private sealed class FakeActivity(decimal todayTotal = 0m, int paymentsInLastMinute = 0) : IPaymentActivityReader
    {
        public Task<PaymentActivity> GetAsync(string customerId, CancellationToken cancellationToken = default)
            => Task.FromResult(new PaymentActivity(todayTotal, paymentsInLastMinute));
    }

    private static FraudScreeningAdapter NewAdapter(FakeProfiles? profiles = null, FakeActivity? activity = null)
        => new(
            new FraudCheckService(new FraudOptions()),
            profiles ?? new FakeProfiles(),
            activity ?? new FakeActivity());

    private static FraudScreeningRequest Request(decimal amount = 100m) => new("cust-1", amount);

    [Fact]
    public async Task Normal_Payment_Passes()
    {
        var result = await NewAdapter().ScreenAsync(Request());

        Assert.True(result.Passed);
    }

    [Fact]
    public async Task Blocked_Customer_Is_Rejected()
    {
        var result = await NewAdapter(profiles: new FakeProfiles(isBlocked: true)).ScreenAsync(Request());

        Assert.False(result.Passed);
        Assert.NotNull(result.Reason);
    }

    [Fact]
    public async Task Basic_Customer_Over_Daily_Limit_Is_Rejected()
    {
        var adapter = NewAdapter(activity: new FakeActivity(todayTotal: 4950m));

        var result = await adapter.ScreenAsync(Request(100m));

        Assert.False(result.Passed);
    }

    [Fact]
    public async Task Verified_Customer_Gets_The_Higher_Daily_Limit()
    {
        var adapter = NewAdapter(
            profiles: new FakeProfiles(isVerified: true),
            activity: new FakeActivity(todayTotal: 4950m));

        var result = await adapter.ScreenAsync(Request(100m));

        Assert.True(result.Passed);
    }

    [Fact]
    public async Task Too_Many_Recent_Payments_Is_Rejected()
    {
        var adapter = NewAdapter(activity: new FakeActivity(paymentsInLastMinute: 6));

        var result = await adapter.ScreenAsync(Request());

        Assert.False(result.Passed);
    }
}