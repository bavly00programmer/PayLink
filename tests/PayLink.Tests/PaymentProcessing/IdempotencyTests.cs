using PayLink.Modules.PaymentProcessing.Application.Payments;

namespace PayLink.Tests.PaymentProcessing;

public sealed class IdempotencyTests
{
    private static PaymentService NewService(InMemoryPaymentRepository repo)
        => new(repo, new FakeFraudScreening(), new FakeWalletGateway());

    private static InitiatePaymentCommand Cmd(string customer = "cust-1", string key = "key-1", decimal amount = 100m)
        => new(customer, key, 1, amount, 2.5m);

    [Fact]
    public async Task Same_Key_Twice_Returns_The_First_Payment_And_Stores_One()
    {
        var repo = new InMemoryPaymentRepository();
        var service = NewService(repo);

        var first = await service.InitiateAsync(Cmd());
        var second = await service.InitiateAsync(Cmd());

        Assert.Same(first, second);
        Assert.Single(repo.Items);
    }

    [Fact]
    public async Task Different_Keys_Create_Different_Payments()
    {
        var repo = new InMemoryPaymentRepository();
        var service = NewService(repo);

        await service.InitiateAsync(Cmd(key: "key-1"));
        await service.InitiateAsync(Cmd(key: "key-2"));

        Assert.Equal(2, repo.Items.Count);
    }

    [Fact]
    public async Task Same_Key_For_Different_Customers_Is_Independent()
    {
        var repo = new InMemoryPaymentRepository();
        var service = NewService(repo);

        await service.InitiateAsync(Cmd(customer: "cust-1"));
        await service.InitiateAsync(Cmd(customer: "cust-2"));

        Assert.Equal(2, repo.Items.Count);
    }
}