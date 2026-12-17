using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.PaymentProcessing.Domain.Payments;
using PayLink.Modules.PaymentProcessing.Infrastructure.Persistence;

namespace PayLink.Tests.PaymentProcessing;

public sealed class EfPaymentActivityReaderTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);

    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public EfPaymentActivityReaderTests()
    {
        _connection.Open();
        using var db = NewContext();
        db.Database.EnsureCreated();
    }

    public void Dispose() => _connection.Dispose();

    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private PaymentProcessingDbContext NewContext()
        => new(new DbContextOptionsBuilder<PaymentProcessingDbContext>().UseSqlite(_connection).Options);

    private async Task SeedAsync(string customerId, decimal amount, PaymentStatus status, DateTimeOffset createdAt)
    {
        await using var db = NewContext();
        db.Payments.Add(new PaymentRecord
        {
            Id = Guid.NewGuid(),
            Reference = $"PAY-{Guid.NewGuid():N}",
            CustomerId = customerId,
            IdempotencyKey = Guid.NewGuid().ToString("N"),
            BillerServiceId = 1,
            BillAmount = amount,
            FeeAmount = 0m,
            Status = status,
            CreatedAt = createdAt
        });
        await db.SaveChangesAsync();
    }

    private async Task<PaymentActivity> ReadAsync(string customerId)
    {
        await using var db = NewContext();
        return await new EfPaymentActivityReader(db, new FixedClock(Now)).GetAsync(customerId);
    }

    [Fact]
    public async Task Customer_With_No_Payments_Has_No_Activity()
    {
        var activity = await ReadAsync("cust-1");

        Assert.Equal(0m, activity.TodayTotal);
        Assert.Equal(0, activity.PaymentsInLastMinute);
    }

    [Fact]
    public async Task Today_Total_Counts_Only_Money_That_Is_Held_Or_Paid_Today()
    {
        await SeedAsync("cust-1", 100m, PaymentStatus.Completed, Now.AddHours(-1));
        await SeedAsync("cust-1", 50m, PaymentStatus.FundsHeld, Now.AddHours(-2));
        await SeedAsync("cust-1", 25m, PaymentStatus.Unknown, Now.AddHours(-3));
        await SeedAsync("cust-1", 500m, PaymentStatus.Rejected, Now.AddHours(-1));   // never charged
        await SeedAsync("cust-1", 300m, PaymentStatus.Failed, Now.AddHours(-1));     // never charged
        await SeedAsync("cust-1", 1000m, PaymentStatus.Completed, Now.AddDays(-1));  // yesterday
        await SeedAsync("cust-2", 70m, PaymentStatus.Completed, Now.AddHours(-1));   // someone else

        var activity = await ReadAsync("cust-1");

        Assert.Equal(175m, activity.TodayTotal);
    }

    [Fact]
    public async Task Payments_In_The_Last_Minute_Counts_Every_Attempt_Of_That_Customer()
    {
        await SeedAsync("cust-1", 10m, PaymentStatus.Rejected, Now.AddSeconds(-10));
        await SeedAsync("cust-1", 10m, PaymentStatus.Completed, Now.AddSeconds(-30));
        await SeedAsync("cust-1", 10m, PaymentStatus.FundsHeld, Now.AddSeconds(-59));
        await SeedAsync("cust-1", 10m, PaymentStatus.Completed, Now.AddMinutes(-2));  // too old
        await SeedAsync("cust-2", 10m, PaymentStatus.Completed, Now.AddSeconds(-5));  // someone else

        var activity = await ReadAsync("cust-1");

        Assert.Equal(3, activity.PaymentsInLastMinute);
    }
}