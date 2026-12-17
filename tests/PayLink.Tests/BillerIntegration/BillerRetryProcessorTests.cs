using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using PayLink.Modules.BillerIntegration.Application.Billers;
using PayLink.Modules.BillerIntegration.Domain.Retries;
using PayLink.Modules.BillerIntegration.Infrastructure.Persistence;
using PayLink.Modules.BillerIntegration.Infrastructure.Retries;

namespace PayLink.Tests.BillerIntegration;

public sealed class BillerRetryProcessorTests
{
    private sealed class MutableTimeProvider(DateTimeOffset initialUtc) : TimeProvider
    {
        private DateTimeOffset _now = initialUtc;
        public override DateTimeOffset GetUtcNow() => _now;
        public void Advance(TimeSpan delta) => _now = _now.Add(delta);
    }

    private sealed class StubStatusReader(string billerCode, Func<string, BillerResult> onQuery) : IBillerPaymentStatusReader
    {
        public string BillerCode { get; } = billerCode;
        public int CallCount { get; private set; }

        public Task<BillerResult> QueryStatusAsync(string paymentReference, CancellationToken cancellationToken = default)
        {
            CallCount++;
            return Task.FromResult(onQuery(paymentReference));
        }
    }

    private sealed class RecordingResolutionGateway : IPaymentResolutionGateway
    {
        public List<(string Reference, BillerOutcome Outcome, string? Reason)> Calls { get; } = [];

        public Task<bool> ResolveBillerOutcomeAsync(
            string paymentReference,
            BillerOutcome outcome,
            string? failureReason = null,
            CancellationToken cancellationToken = default)
        {
            Calls.Add((paymentReference, outcome, failureReason));
            return Task.FromResult(true);
        }
    }

    private static async Task<(BillerIntegrationDbContext Db, SqliteConnection Connection)> CreateDbAsync()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();

        var options = new DbContextOptionsBuilder<BillerIntegrationDbContext>()
            .UseSqlite(connection)
            .Options;

        var db = new BillerIntegrationDbContext(options);
        await db.Database.EnsureCreatedAsync();
        return (db, connection);
    }

    [Fact]
    public async Task ProcessDueJobsAsync_Resolves_Success_And_Marks_Job_Resolved()
    {
        var (db, connection) = await CreateDbAsync();
        await using var _ = db;
        await using var __ = connection;

        var t0 = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
        var timeProvider = new MutableTimeProvider(t0);

        db.BillerRetryJobs.Add(BillerRetryJob.Create("PAY-OK-1", "TOPUPNET", null, t0.AddMinutes(1), t0));
        await db.SaveChangesAsync();

        timeProvider.Advance(TimeSpan.FromMinutes(1));

        var reader = new StubStatusReader("TOPUPNET", _ => new BillerResult(BillerOutcome.Success, BillerTransactionId: "TOP-99"));
        var gateway = new RecordingResolutionGateway();
        var processor = new BillerRetryProcessor(
            db,
            new QueryBillerStatusCommand([reader]),
            gateway,
            timeProvider,
            Options.Create(new BillerRetryOptions()),
            NullLogger<BillerRetryProcessor>.Instance);

        var processed = await processor.ProcessDueJobsAsync();

        Assert.Equal(1, processed);
        Assert.Equal(1, reader.CallCount);
        var resolution = Assert.Single(gateway.Calls);
        Assert.Equal("PAY-OK-1", resolution.Reference);
        Assert.Equal(BillerOutcome.Success, resolution.Outcome);

        var job = await db.BillerRetryJobs.SingleAsync();
        Assert.Equal(BillerRetryJobStatus.Resolved, job.Status);
    }

    [Fact]
    public async Task ProcessDueJobsAsync_Resolves_Refused_And_Marks_Job_Resolved()
    {
        var (db, connection) = await CreateDbAsync();
        await using var _ = db;
        await using var __ = connection;

        var t0 = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
        var timeProvider = new MutableTimeProvider(t0);

        db.BillerRetryJobs.Add(BillerRetryJob.Create("PAY-REF-1", "ELECTROCO", null, t0.AddMinutes(1), t0));
        await db.SaveChangesAsync();

        timeProvider.Advance(TimeSpan.FromMinutes(1));

        var reader = new StubStatusReader("ELECTROCO", _ => new BillerResult(BillerOutcome.Refused, "INVALID_METER", "Bad meter"));
        var gateway = new RecordingResolutionGateway();
        var processor = new BillerRetryProcessor(
            db,
            new QueryBillerStatusCommand([reader]),
            gateway,
            timeProvider,
            Options.Create(new BillerRetryOptions()),
            NullLogger<BillerRetryProcessor>.Instance);

        var processed = await processor.ProcessDueJobsAsync();

        Assert.Equal(1, processed);
        var resolution = Assert.Single(gateway.Calls);
        Assert.Equal("PAY-REF-1", resolution.Reference);
        Assert.Equal(BillerOutcome.Refused, resolution.Outcome);
        Assert.Equal("Bad meter", resolution.Reason);

        var job = await db.BillerRetryJobs.SingleAsync();
        Assert.Equal(BillerRetryJobStatus.Resolved, job.Status);
    }

    [Fact]
    public async Task ProcessDueJobsAsync_Schedules_1m_5m_15m_And_Exhausts_After_Three_Failed_Attempts()
    {
        var (db, connection) = await CreateDbAsync();
        await using var _ = db;
        await using var __ = connection;

        var t0 = new DateTimeOffset(2026, 12, 17, 12, 0, 0, TimeSpan.Zero);
        var timeProvider = new MutableTimeProvider(t0);

        db.BillerRetryJobs.Add(BillerRetryJob.Create("PAY-EXH-1", "TOPUPNET", null, t0.AddMinutes(1), t0));
        await db.SaveChangesAsync();

        var reader = new StubStatusReader("TOPUPNET", _ => new BillerResult(BillerOutcome.Timeout, "TIMEOUT", "Still timed out"));
        var gateway = new RecordingResolutionGateway();
        var processor = new BillerRetryProcessor(
            db,
            new QueryBillerStatusCommand([reader]),
            gateway,
            timeProvider,
            Options.Create(new BillerRetryOptions()),
            NullLogger<BillerRetryProcessor>.Instance);

        // Before 1m: nothing due
        Assert.Equal(0, await processor.ProcessDueJobsAsync());

        // Attempt 1 at +1m -> next attempt at +5m
        timeProvider.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(1, await processor.ProcessDueJobsAsync());
        var job = await db.BillerRetryJobs.SingleAsync();
        Assert.Equal(1, job.AttemptCount);
        Assert.Equal(BillerRetryJobStatus.Pending, job.Status);
        Assert.Equal(timeProvider.GetUtcNow().AddMinutes(5), job.NextAttemptAt);

        // Before +5m: nothing due
        timeProvider.Advance(TimeSpan.FromMinutes(4));
        Assert.Equal(0, await processor.ProcessDueJobsAsync());

        // Attempt 2 at +5m -> next attempt at +15m
        timeProvider.Advance(TimeSpan.FromMinutes(1));
        Assert.Equal(1, await processor.ProcessDueJobsAsync());
        await db.Entry(job).ReloadAsync();
        Assert.Equal(2, job.AttemptCount);
        Assert.Equal(BillerRetryJobStatus.Pending, job.Status);
        Assert.Equal(timeProvider.GetUtcNow().AddMinutes(15), job.NextAttemptAt);

        // Attempt 3 at +15m -> Exhausted
        timeProvider.Advance(TimeSpan.FromMinutes(15));
        Assert.Equal(1, await processor.ProcessDueJobsAsync());
        await db.Entry(job).ReloadAsync();
        Assert.Equal(3, job.AttemptCount);
        Assert.Equal(BillerRetryJobStatus.Exhausted, job.Status);
        Assert.Empty(gateway.Calls);
        Assert.Equal(3, reader.CallCount);
    }
}
