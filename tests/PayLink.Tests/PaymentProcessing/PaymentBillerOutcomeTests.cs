using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Tests.PaymentProcessing;

public sealed class PaymentBillerOutcomeTests
{
    private static InitiatePaymentCommand Cmd(string key = "key-1")
        => new("cust-1", key, 1, 100m, 2.5m);

    [Fact]
    public async Task Biller_Success_Completes_And_Captures_The_Hold()
    {
        var wallet = new FakeWalletGateway();
        var biller = new FakeBillerGateway(BillerOutcome.Success);
        var service = TestServices.Create(wallet: wallet, biller: biller);

        var payment = await service.InitiateAsync(Cmd());

        Assert.Equal(PaymentStatus.Completed, payment.Status);
        Assert.Equal(payment.Reference, Assert.Single(wallet.Captured));
        Assert.Empty(wallet.Released);

        var request = Assert.Single(biller.Requests);
        Assert.Equal(payment.Reference, request.PaymentReference);
        Assert.Equal(100m, request.Amount);
    }

    [Fact]
    public async Task Biller_Refusal_Fails_The_Payment_And_Releases_The_Hold()
    {
        var wallet = new FakeWalletGateway();
        var service = TestServices.Create(wallet: wallet, biller: new FakeBillerGateway(BillerOutcome.Refused));

        var payment = await service.InitiateAsync(Cmd());

        Assert.Equal(PaymentStatus.Failed, payment.Status);
        Assert.Equal(payment.Reference, Assert.Single(wallet.Released));
        Assert.Empty(wallet.Captured);
    }

    [Fact]
    public async Task Biller_Timeout_Leaves_Payment_Unknown_And_Keeps_The_Hold()
    {
        var wallet = new FakeWalletGateway();
        var service = TestServices.Create(wallet: wallet, biller: new FakeBillerGateway(BillerOutcome.Timeout));

        var payment = await service.InitiateAsync(Cmd());

        Assert.Equal(PaymentStatus.Unknown, payment.Status);
        Assert.Empty(wallet.Released);
        Assert.Empty(wallet.Captured);
    }

    [Fact]
    public async Task Rejected_By_Fraud_Never_Calls_The_Biller()
    {
        var biller = new FakeBillerGateway();
        var service = TestServices.Create(fraud: new FakeFraudScreening(passes: false), biller: biller);

        await service.InitiateAsync(Cmd());

        Assert.Empty(biller.Requests);
    }

    [Fact]
    public async Task Insufficient_Funds_Never_Calls_The_Biller()
    {
        var biller = new FakeBillerGateway();
        var service = TestServices.Create(wallet: new FakeWalletGateway(canHold: false), biller: biller);

        await service.InitiateAsync(Cmd());

        Assert.Empty(biller.Requests);
    }

    [Fact]
    public async Task Duplicate_Request_Calls_The_Biller_Only_Once()
    {
        var biller = new FakeBillerGateway();
        var service = TestServices.Create(biller: biller);

        await service.InitiateAsync(Cmd());
        await service.InitiateAsync(Cmd());

        Assert.Single(biller.Requests);
    }
}