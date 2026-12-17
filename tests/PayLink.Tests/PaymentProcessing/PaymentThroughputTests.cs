using System.Diagnostics;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;

namespace PayLink.Tests.PaymentProcessing;

// Non-functional requirement: 100 payments per second.
// Measured at the application-service level with in-memory fakes (the biller fake adds 10 ms of latency),
// so it checks the processing logic, not a real SQL Server.
public sealed class PaymentThroughputTests
{
    [Fact]
    public async Task Processes_At_Least_One_Hundred_Payments_Per_Second()
    {
        const int paymentCount = 1000;
        var repo = new InMemoryPaymentRepository();
        var wallet = new FakeWalletGateway(balance: 1_000_000m);
        var biller = new FakeBillerGateway(delayMs: 10);
        var service = TestServices.Create(repo, wallet: wallet, biller: biller);

        var stopwatch = Stopwatch.StartNew();
        var results = await Task.WhenAll(
            Enumerable.Range(0, paymentCount).Select(i =>
                Task.Run(() => service.InitiateAsync(new InitiatePaymentCommand($"cust-{i}", $"key-{i}", 1, 10m, 2.5m)))));
        stopwatch.Stop();

        Assert.All(results, payment => Assert.Equal(PaymentStatus.Completed, payment.Status));
        Assert.Equal(paymentCount, repo.Items.Count);

        var paymentsPerSecond = paymentCount / stopwatch.Elapsed.TotalSeconds;
        Assert.True(paymentsPerSecond >= 100, $"Only {paymentsPerSecond:F0} payments per second.");
    }
}