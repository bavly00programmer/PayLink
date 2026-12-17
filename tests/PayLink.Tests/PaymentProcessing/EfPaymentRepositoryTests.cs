using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.Tests.PaymentProcessing;

public sealed class EfPaymentRepositoryTests : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public EfPaymentRepositoryTests()
    {
        _connection.Open();
        using var db = NewContext();
        db.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    // A fresh context per step simulates separate requests hitting the same database.
    private PaymentProcessingDbContext NewContext()
        => new(new DbContextOptionsBuilder<PaymentProcessingDbContext>().UseSqlite(_connection).Options);

    private static Payment NewPayment(string customerId = "cust-1", string key = "key-1")
        => Payment.Create(customerId, key, 7, 100m, 2.5m);

    [Fact]
    public async Task Added_Payment_Can_Be_Found_By_Idempotency_Key()
    {
        var payment = NewPayment();
        await using (var db = NewContext())
        {
            await new EfPaymentRepository(db).AddAsync(payment);
        }

        await using var readDb = NewContext();
        var found = await new EfPaymentRepository(readDb).FindByIdempotencyKeyAsync("cust-1", "key-1");

        Assert.NotNull(found);
        Assert.Equal(payment.Reference, found.Reference);
        Assert.Equal(7, found.BillerServiceId);
        Assert.Equal(102.5m, found.TotalAmount);
        Assert.Equal(PaymentStatus.Initiated, found.Status);
    }

    [Fact]
    public async Task Agent_and_promotion_details_survive_payment_persistence()
    {
        var payment = Payment.Create("cust-1", "agent-key", 7, 100m, 0m, "agent-1", promotionApplied: true);
        await using (var db = NewContext())
            await new EfPaymentRepository(db).AddAsync(payment);

        await using var readDb = NewContext();
        var found = await new EfPaymentRepository(readDb).FindByIdempotencyKeyAsync("cust-1", "agent-key");

        Assert.NotNull(found);
        Assert.Equal("agent-1", found.AgentId);
        Assert.True(found.PromotionApplied);
    }

    [Fact]
    public async Task Same_Customer_And_Key_Twice_Throws_DuplicatePayment()
    {
        await using (var db = NewContext())
        {
            await new EfPaymentRepository(db).AddAsync(NewPayment());
        }

        await using var secondDb = NewContext();

        await Assert.ThrowsAsync<DuplicatePaymentException>(
            () => new EfPaymentRepository(secondDb).AddAsync(NewPayment()));
    }

    [Fact]
    public async Task Same_Key_For_A_Different_Customer_Is_Allowed()
    {
        await using (var db = NewContext())
        {
            await new EfPaymentRepository(db).AddAsync(NewPayment("cust-1", "key-1"));
        }

        await using var secondDb = NewContext();
        await new EfPaymentRepository(secondDb).AddAsync(NewPayment("cust-2", "key-1"));

        await using var readDb = NewContext();
        Assert.NotNull(await new EfPaymentRepository(readDb).FindByIdempotencyKeyAsync("cust-2", "key-1"));
    }

    [Fact]
    public async Task Update_Persists_The_New_Status_And_History()
    {
        await using (var db = NewContext())
        {
            await new EfPaymentRepository(db).AddAsync(NewPayment());
        }

        await using (var db = NewContext())
        {
            var repository = new EfPaymentRepository(db);
            var loaded = await repository.FindByIdempotencyKeyAsync("cust-1", "key-1");
            Assert.NotNull(loaded);

            loaded.HoldFunds();
            loaded.SendToBiller();
            await repository.UpdateAsync(loaded);
        }

        await using var readDb = NewContext();
        var reloaded = await new EfPaymentRepository(readDb).FindByIdempotencyKeyAsync("cust-1", "key-1");

        Assert.NotNull(reloaded);
        Assert.Equal(PaymentStatus.SentToBiller, reloaded.Status);
        Assert.Equal(
            new[] { PaymentStatus.Initiated, PaymentStatus.FundsHeld, PaymentStatus.SentToBiller },
            reloaded.History.Select(h => h.Status).ToArray());
    }
}
