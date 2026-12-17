using PayLink.BuildingBlocks.Contracts;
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

    [Fact]
    public async Task CustomerInput_Is_Forwarded_To_BillerPaymentRequest()
    {
        var biller = new FakeBillerGateway(BillerOutcome.Success);
        var service = TestServices.Create(biller: biller);
        var input = new Dictionary<string, string> { ["meterNumber"] = "MTR-9001" };

        await service.InitiateAsync(new InitiatePaymentCommand("cust-1", "key-input", 1, 100m, 2.5m, input));

        var request = Assert.Single(biller.Requests);
        Assert.NotNull(request.CustomerInput);
        Assert.Equal("MTR-9001", request.CustomerInput["meterNumber"]);
    }

    [Fact]
    public async Task Biller_Accepted_Leaves_Payment_SentToBiller_And_Keeps_The_Hold()
    {
        var wallet = new FakeWalletGateway();
        var service = TestServices.Create(wallet: wallet, biller: new FakeBillerGateway(BillerOutcome.Accepted));

        var payment = await service.InitiateAsync(Cmd("key-accepted"));

        Assert.Equal(PaymentStatus.SentToBiller, payment.Status);
        Assert.Single(wallet.Holds);
        Assert.Empty(wallet.Captured);
        Assert.Empty(wallet.Released);
    }

    [Fact]
    public async Task Biller_Success_Publishes_PaymentCompletedIntegrationEvent()
    {
        var publisher = new FakeIntegrationEventPublisher();
        var service = TestServices.Create(biller: new FakeBillerGateway(BillerOutcome.Success), eventPublisher: publisher);

        var payment = await service.InitiateAsync(Cmd("key-evt-ok"));

        var evt = Assert.IsType<PaymentCompletedIntegrationEvent>(Assert.Single(publisher.Published));
        Assert.Equal(payment.Reference, evt.PaymentReference);
        Assert.Equal("cust-1", evt.CustomerId);
        Assert.Equal(1, evt.BillerServiceId);
        Assert.Equal(100m, evt.BillAmount);
        Assert.Equal(2.5m, evt.ServiceFee);
        Assert.Equal(102.5m, evt.TotalAmount);
    }

    [Fact]
    public async Task Biller_Refusal_Publishes_PaymentFailedIntegrationEvent_With_Reason()
    {
        var publisher = new FakeIntegrationEventPublisher();
        var biller = new FakeBillerGateway(BillerOutcome.Refused, failureReason: "Invalid meter number");
        var service = TestServices.Create(biller: biller, eventPublisher: publisher);

        var payment = await service.InitiateAsync(Cmd("key-evt-fail"));

        var evt = Assert.IsType<PaymentFailedIntegrationEvent>(Assert.Single(publisher.Published));
        Assert.Equal(payment.Reference, evt.PaymentReference);
        Assert.Equal("Invalid meter number", evt.FailureReason);
    }

    [Theory]
    [InlineData(BillerOutcome.Accepted)]
    [InlineData(BillerOutcome.Timeout)]
    public async Task Accepted_And_Timeout_Do_Not_Publish_Terminal_Events(BillerOutcome outcome)
    {
        var publisher = new FakeIntegrationEventPublisher();
        var service = TestServices.Create(biller: new FakeBillerGateway(outcome), eventPublisher: publisher);

        await service.InitiateAsync(Cmd($"key-evt-{outcome}"));

        Assert.Empty(publisher.Published);
    }
}