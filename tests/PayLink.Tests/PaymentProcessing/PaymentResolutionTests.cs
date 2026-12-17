using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PayLink.BuildingBlocks.Contracts;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.Tests.PaymentProcessing;

public sealed class PaymentResolutionTests
{
    [Theory]
    [InlineData(BillerOutcome.Accepted)]
    [InlineData(BillerOutcome.Timeout)]
    public async Task Resolve_Success_From_SentToBiller_Or_Unknown_Completes_Captures_And_Publishes(BillerOutcome initialOutcome)
    {
        var repo = new InMemoryPaymentRepository();
        var wallet = new FakeWalletGateway();
        var publisher = new FakeIntegrationEventPublisher();
        var service = TestServices.Create(
            repo: repo,
            wallet: wallet,
            biller: new FakeBillerGateway(initialOutcome),
            eventPublisher: publisher);

        var payment = await service.InitiateAsync(new InitiatePaymentCommand("cust-1", "key-1", 1, 100m, 2.5m));
        Assert.Empty(publisher.Published);

        var resolved = await service.ResolveBillerOutcomeAsync(payment.Reference, BillerOutcome.Success);

        Assert.True(resolved);
        var updated = await repo.FindByIdempotencyKeyAsync("cust-1", "key-1");
        Assert.NotNull(updated);
        Assert.Equal(PaymentStatus.Completed, updated.Status);
        Assert.Equal(payment.Reference, Assert.Single(wallet.Captured));
        Assert.Empty(wallet.Released);

        var evt = Assert.IsType<PaymentCompletedIntegrationEvent>(Assert.Single(publisher.Published));
        Assert.Equal(payment.Reference, evt.PaymentReference);
    }

    [Theory]
    [InlineData(BillerOutcome.Accepted)]
    [InlineData(BillerOutcome.Timeout)]
    public async Task Resolve_Refused_From_SentToBiller_Or_Unknown_Fails_Releases_And_Publishes(BillerOutcome initialOutcome)
    {
        var repo = new InMemoryPaymentRepository();
        var wallet = new FakeWalletGateway();
        var publisher = new FakeIntegrationEventPublisher();
        var service = TestServices.Create(
            repo: repo,
            wallet: wallet,
            biller: new FakeBillerGateway(initialOutcome),
            eventPublisher: publisher);

        var payment = await service.InitiateAsync(new InitiatePaymentCommand("cust-1", "key-1", 1, 100m, 2.5m));

        var resolved = await service.ResolveBillerOutcomeAsync(payment.Reference, BillerOutcome.Refused, "Biller declined");

        Assert.True(resolved);
        var updated = await repo.FindByIdempotencyKeyAsync("cust-1", "key-1");
        Assert.NotNull(updated);
        Assert.Equal(PaymentStatus.Failed, updated.Status);
        Assert.Equal(payment.Reference, Assert.Single(wallet.Released));
        Assert.Empty(wallet.Captured);

        var evt = Assert.IsType<PaymentFailedIntegrationEvent>(Assert.Single(publisher.Published));
        Assert.Equal(payment.Reference, evt.PaymentReference);
        Assert.Equal("Biller declined", evt.FailureReason);
    }

    [Theory]
    [InlineData(BillerOutcome.Success)]
    [InlineData(BillerOutcome.Refused)]
    public async Task Resolve_On_Terminal_Payment_Returns_False_As_Idempotent_NoOp(BillerOutcome initialOutcome)
    {
        var repo = new InMemoryPaymentRepository();
        var wallet = new FakeWalletGateway();
        var publisher = new FakeIntegrationEventPublisher();
        var service = TestServices.Create(
            repo: repo,
            wallet: wallet,
            biller: new FakeBillerGateway(initialOutcome),
            eventPublisher: publisher);

        var payment = await service.InitiateAsync(new InitiatePaymentCommand("cust-1", "key-1", 1, 100m, 2.5m));
        var countBefore = publisher.Published.Count;

        var resolved = await service.ResolveBillerOutcomeAsync(payment.Reference, BillerOutcome.Success);

        Assert.False(resolved);
        Assert.Equal(countBefore, publisher.Published.Count);
    }

    [Fact]
    public async Task Concurrent_Resolutions_With_EfRepository_Throw_On_Stale_Status()
    {
        var dbName = $"PayLinkResolutionRace_{Guid.NewGuid():N}";
        var connectionString = $"DataSource={dbName};Mode=Memory;Cache=Shared";
        using var keepAlive = new SqliteConnection(connectionString);
        await keepAlive.OpenAsync();

        var dbOptions = new DbContextOptionsBuilder<PaymentProcessingDbContext>()
            .UseSqlite(connectionString)
            .Options;

        await using (var setupDb = new PaymentProcessingDbContext(dbOptions))
        {
            await setupDb.Database.EnsureCreatedAsync();
        }

        string reference;
        await using (var initDb = new PaymentProcessingDbContext(dbOptions))
        {
            var initService = new PaymentService(
                new EfPaymentRepository(initDb),
                new FakeFraudScreening(),
                new FakeWalletGateway(),
                new FakeBillerGateway(BillerOutcome.Accepted));
            var payment = await initService.InitiateAsync(new InitiatePaymentCommand("cust-1", "key-ef-race", 1, 100m, 2.5m));
            reference = payment.Reference;
        }

        // Load tracked in both contexts before either saves to deterministically exercise the concurrency token.
        await using var db1 = new PaymentProcessingDbContext(dbOptions);
        await using var db2 = new PaymentProcessingDbContext(dbOptions);
        var repo1 = new EfPaymentRepository(db1);
        var repo2 = new EfPaymentRepository(db2);

        var p1 = await repo1.FindByReferenceForUpdateAsync(reference);
        var p2 = await repo2.FindByReferenceForUpdateAsync(reference);
        Assert.NotNull(p1);
        Assert.NotNull(p2);

        p1.Complete();
        await repo1.UpdateAsync(p1);

        p2.Fail();
        await Assert.ThrowsAsync<ConcurrentPaymentUpdateException>(() => repo2.UpdateAsync(p2));
    }

    [Fact]
    public async Task Concurrent_Resolutions_Allow_Only_One_Winner()
    {
        var wallet = new FakeWalletGateway();
        var publisher = new FakeIntegrationEventPublisher();
        using var barrier = new SemaphoreSlim(0, 2);
        var inMemRepo = new InMemoryPaymentRepository();
        var memInit = TestServices.Create(repo: inMemRepo, biller: new FakeBillerGateway(BillerOutcome.Accepted));
        var memPayment = await memInit.InitiateAsync(new InitiatePaymentCommand("cust-2", "key-mem-race", 1, 100m, 2.5m));

        Task<bool> RunResolve(BillerOutcome outcome) => Task.Run(async () =>
        {
            var svc = TestServices.Create(repo: inMemRepo, wallet: wallet, eventPublisher: publisher);
            await barrier.WaitAsync();
            return await svc.ResolveBillerOutcomeAsync(memPayment.Reference, outcome, "late refusal");
        });

        var t1 = RunResolve(BillerOutcome.Success);
        var t2 = RunResolve(BillerOutcome.Refused);
        barrier.Release(2);

        var results = await Task.WhenAll(t1, t2);

        Assert.Equal(1, results.Count(r => r));
        Assert.Equal(1, results.Count(r => !r));
        Assert.Single(publisher.Published);
        Assert.Equal(1, wallet.Captured.Count + wallet.Released.Count);
    }
}
