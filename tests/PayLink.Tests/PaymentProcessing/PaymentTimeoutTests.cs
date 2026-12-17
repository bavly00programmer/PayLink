using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Tests.PaymentProcessing;

public sealed class PaymentTimeoutTests
{
    [Fact]
    public async Task Slow_Biller_Makes_Payment_Unknown_And_Keeps_The_Hold()
    {
        var wallet = new FakeWalletGateway();
        var biller = new FakeBillerGateway(BillerOutcome.Success, delayMs: 2000);
        var service = TestServices.Create(
            wallet: wallet,
            biller: biller,
            options: new PaymentOptions { BillerTimeout = TimeSpan.FromMilliseconds(50) });

        var payment = await service.InitiateAsync(new("cust-1", "key-1", 1, 100m, 2.5m));

        Assert.Equal(PaymentStatus.Unknown, payment.Status);
        Assert.Single(wallet.Holds);
        Assert.Empty(wallet.Released);
        Assert.Empty(wallet.Captured);
    }
}
