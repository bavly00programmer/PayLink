using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Tests.PaymentProcessing;

public sealed class ConcurrencyTests
{
    [Fact]
    public async Task Concurrent_Duplicate_Requests_Charge_Only_Once()
    {
        var repo = new InMemoryPaymentRepository();
        var wallet = new FakeWalletGateway();
        var biller = new FakeBillerGateway(delayMs: 50);
        var service = TestServices.Create(repo, wallet: wallet, biller: biller);
        var command = new InitiatePaymentCommand("cust-1", "key-1", 1, 100m, 2.5m);

        var results = await Task.WhenAll(
            Enumerable.Range(0, 20).Select(_ => Task.Run(() => service.InitiateAsync(command))));

        Assert.Single(repo.Items);
        Assert.Single(wallet.Holds);
        Assert.Single(biller.Requests);
        Assert.All(results, payment => Assert.Equal(results[0].Reference, payment.Reference));
    }

    [Fact]
    public async Task Two_Payments_From_The_Same_Wallet_Only_One_Succeeds()
    {
        var wallet = new FakeWalletGateway(balance: 150m);
        var service = TestServices.Create(wallet: wallet, biller: new FakeBillerGateway(delayMs: 50));

        var results = await Task.WhenAll(
            Task.Run(() => service.InitiateAsync(new("cust-1", "key-1", 1, 100m, 2.5m))),
            Task.Run(() => service.InitiateAsync(new("cust-1", "key-2", 1, 100m, 2.5m))));

        Assert.Equal(1, results.Count(p => p.Status == PaymentStatus.Completed));
        Assert.Equal(1, results.Count(p => p.Status == PaymentStatus.Rejected));
        Assert.True(wallet.Available >= 0);
    }
}