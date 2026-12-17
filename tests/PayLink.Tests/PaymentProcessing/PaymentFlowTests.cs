using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Tests.PaymentProcessing;

public sealed class PaymentFlowTests
{
    private static InitiatePaymentCommand Cmd(string key = "key-1")
        => new("cust-1", key, 1, 100m, 2.5m);

    [Fact]
    public async Task Fraud_Failure_Rejects_Payment_Without_Holding_Funds()
    {
        var wallet = new FakeWalletGateway();
        var service = TestServices.Create(fraud: new FakeFraudScreening(passes: false), wallet: wallet);

        var payment = await service.InitiateAsync(Cmd());

        Assert.Equal(PaymentStatus.Rejected, payment.Status);
        Assert.Empty(wallet.Holds);
    }

    [Fact]
    public async Task Insufficient_Funds_Rejects_Payment()
    {
        var service = TestServices.Create(wallet: new FakeWalletGateway(canHold: false));

        var payment = await service.InitiateAsync(Cmd());

        Assert.Equal(PaymentStatus.Rejected, payment.Status);
    }

    [Fact]
    public async Task Passing_Checks_Hold_The_Total_Amount()
    {
        var wallet = new FakeWalletGateway();
        var service = TestServices.Create(wallet: wallet);

        var payment = await service.InitiateAsync(Cmd());

        var hold = Assert.Single(wallet.Holds);
        Assert.Equal("cust-1", hold.CustomerId);
        Assert.Equal(payment.Reference, hold.Reference);
        Assert.Equal(102.5m, hold.Amount);
    }

    [Fact]
    public async Task Fraud_Screening_Runs_Once_Per_New_Payment()
    {
        var fraud = new FakeFraudScreening();
        var service = TestServices.Create(fraud: fraud);

        await service.InitiateAsync(Cmd());

        Assert.Equal(1, fraud.Calls);
    }

    [Fact]
    public async Task Duplicate_Request_Does_Not_Hold_Funds_Twice()
    {
        var wallet = new FakeWalletGateway();
        var service = TestServices.Create(wallet: wallet);

        await service.InitiateAsync(Cmd());
        await service.InitiateAsync(Cmd());

        Assert.Single(wallet.Holds);
    }
}