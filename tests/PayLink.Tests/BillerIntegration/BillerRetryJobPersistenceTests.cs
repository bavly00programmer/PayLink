using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PayLink.Modules.BillerIntegration.Domain.Retries;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;

namespace PayLink.Tests.BillerIntegration;

public sealed class BillerRetryJobPersistenceTests
{
    [Fact]
    public async Task Sqlite_Persists_And_Queries_Due_Retry_Jobs_Using_UtcTicks_Converter()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<BillerIntegrationDbContext>()
            .UseSqlite(connection)
            .Options;

        await using (var db = new BillerIntegrationDbContext(options))
        {
            await db.Database.EnsureCreatedAsync();

            var createdAt = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
            var dueJob = BillerRetryJob.Create(
                "PAY-DUE-1",
                "ELECTROCO",
                new Dictionary<string, string> { ["MeterNumber"] = "MTR-1001" },
                nextAttemptAt: createdAt.AddMinutes(1),
                createdAt: createdAt);

            var futureJob = BillerRetryJob.Create(
                "PAY-FUTURE-1",
                "TOPUPNET",
                new Dictionary<string, string> { ["MobileNumber"] = "01012345678" },
                nextAttemptAt: createdAt.AddMinutes(5),
                createdAt: createdAt);

            db.BillerRetryJobs.AddRange(dueJob, futureJob);
            await db.SaveChangesAsync();
        }

        await using (var db = new BillerIntegrationDbContext(options))
        {
            var pollTime = new DateTimeOffset(2026, 12, 17, 12, 1, 30, TimeSpan.Zero);
            var dueJobs = await db.BillerRetryJobs
                .Where(x => x.Status == BillerRetryJobStatus.Pending && x.NextAttemptAt <= pollTime)
                .ToListAsync();

            var job = Assert.Single(dueJobs);
            Assert.Equal("PAY-DUE-1", job.PaymentReference);
            Assert.Equal("ELECTROCO", job.BillerCode);
            Assert.Equal(0, job.AttemptCount);
            Assert.Equal(BillerRetryJobStatus.Pending, job.Status);
            Assert.Equal("MTR-1001", job.GetCustomerInput()["MeterNumber"]);
        }
    }
}
