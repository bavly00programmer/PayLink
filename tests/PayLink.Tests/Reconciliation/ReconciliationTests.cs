using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.Reconciliation.Application.Reconciliation;
using PayLink.Modules.Reconciliation.Domain.Reconciliation;
using PayLink.Modules.Reconciliation.Infrastructure.Persistence;

namespace PayLink.Tests.Reconciliation;

public sealed class ReconciliationTests
{
    [Fact]
    public async Task Submitted_job_is_processed_once_and_can_be_recovered_without_an_event()
    {
        await using var fixture = await ReconciliationFixture.CreateAsync();
        var jobs = new EfSettlementJobRepository(fixture.Database);
        var job = SettlementJob.Create(1, new DateOnly(2026, 12, 18), "daily.csv",
            "ExternalPaymentReference,Amount\nPAY-1,10.00", TimeProvider.System.GetUtcNow());
        await jobs.AddAsync(job);
        Assert.Contains(job.Id, await jobs.PendingAsync());
        var processor = new SettlementJobProcessor(jobs, new EfSettlementReportRepository(fixture.Database), fixture.Service);
        await processor.ProcessAsync(job.Id);
        await processor.ProcessAsync(job.Id);
        Assert.Equal(SettlementJobStatus.Completed, job.Status);
        Assert.Equal(job.Id, job.ReportId);
        Assert.Empty(await jobs.PendingAsync());
        Assert.NotNull(await fixture.Service.GetAsync(job.Id));
    }

    [Fact]
    public async Task Invalid_job_is_marked_failed_without_a_report()
    {
        await using var fixture = await ReconciliationFixture.CreateAsync();
        var jobs = new EfSettlementJobRepository(fixture.Database);
        var job = SettlementJob.Create(1, new DateOnly(2026, 12, 18), "bad.csv", "invalid", TimeProvider.System.GetUtcNow());
        await jobs.AddAsync(job);
        await new SettlementJobProcessor(jobs, new EfSettlementReportRepository(fixture.Database), fixture.Service).ProcessAsync(job.Id);
        Assert.Equal(SettlementJobStatus.Failed, job.Status);
        Assert.Null(await fixture.Service.GetAsync(job.Id));
    }

    [Fact]
    public async Task HardCase7_Settlement_listing_internal_Failed_payment_flags_discrepancy_for_support_review()
    {
        await using var fixture = await ReconciliationFixture.CreateAsync();
        var date = new DateOnly(2026, 12, 18);
        fixture.PaymentReader.Records =
        [
            new ReconciliationPaymentSnapshot("PAY-FAIL-007", 1, 100.00m, 2.50m, 102.50m, "Failed", "Biller refused", new DateTimeOffset(2026, 12, 18, 8, 0, 0, TimeSpan.Zero))
        ];

        var csv = """
            ExternalPaymentReference,Amount
            PAY-FAIL-007,102.50
            """;

        var report = await fixture.Service.ReconcileAsync(1, date, "electro-2026-12-18.csv", csv);

        Assert.Equal(1, report.SettlementRecordCount);
        Assert.Equal(0, report.MatchedCount);
        Assert.Equal(102.50m, report.SettledVolume);
        var discrepancy = Assert.Single(report.Discrepancies);
        Assert.Equal("PAY-FAIL-007", discrepancy.Reference);
        Assert.Equal(102.50m, discrepancy.SettlementAmount);
        Assert.Equal(102.50m, discrepancy.InternalAmount);
        Assert.Equal("InternalPaymentFailed", discrepancy.Category);
        Assert.Equal("Failed", discrepancy.InternalStatus);
        Assert.Equal("RequiresSupportReview", discrepancy.Status);

        var reloaded = await fixture.Service.GetAsync(report.Id);
        Assert.NotNull(reloaded);
        Assert.Single(reloaded.Discrepancies);
        Assert.Equal("InternalPaymentFailed", reloaded.Discrepancies[0].Category);
    }

    [Fact]
    public async Task ReconcileAsync_matches_completed_payments_and_flags_all_discrepancy_categories()
    {
        await using var fixture = await ReconciliationFixture.CreateAsync();
        var date = new DateOnly(2026, 12, 18);
        var ts = new DateTimeOffset(2026, 12, 18, 9, 0, 0, TimeSpan.Zero);
        fixture.PaymentReader.Records =
        [
            new ReconciliationPaymentSnapshot("PAY-OK", 2, 49.00m, 1.00m, 50.00m, "Completed", null, ts),
            new ReconciliationPaymentSnapshot("PAY-AMT", 2, 73.50m, 1.50m, 75.00m, "Completed", null, ts),
            new ReconciliationPaymentSnapshot("PAY-UNK", 2, 29.00m, 1.00m, 30.00m, "Unknown", "Timeout", ts),
            new ReconciliationPaymentSnapshot("PAY-MISS-SETTLE", 2, 39.00m, 1.00m, 40.00m, "Completed", null, ts),
            new ReconciliationPaymentSnapshot("PAY-OTHER-BILLER", 99, 9.00m, 1.00m, 10.00m, "Completed", null, ts)
        ];

        var csv = """
            ExternalPaymentReference,Amount
            PAY-OK,50.00
            PAY-OK,50.00
            PAY-AMT,74.00
            PAY-UNK,30.00
            PAY-GHOST,25.00
            """;

        var report = await fixture.Service.ReconcileAsync(2, date, "water-2026-12-18.csv", csv);

        Assert.Equal(5, report.SettlementRecordCount);
        Assert.Equal(1, report.MatchedCount);
        Assert.Equal(229.00m, report.SettledVolume);

        Assert.Contains(report.Discrepancies, d => d.Reference == "PAY-OK" && d.Category == "DuplicateSettlementReference");
        Assert.Contains(report.Discrepancies, d => d.Reference == "PAY-AMT" && d.Category == "AmountMismatch" && d.SettlementAmount == 74.00m && d.InternalAmount == 75.00m);
        Assert.Contains(report.Discrepancies, d => d.Reference == "PAY-UNK" && d.Category == "InternalPaymentNotCompleted" && d.InternalStatus == "Unknown");
        Assert.Contains(report.Discrepancies, d => d.Reference == "PAY-GHOST" && d.Category == "MissingInternalPayment" && d.InternalAmount is null);
        Assert.Contains(report.Discrepancies, d => d.Reference == "PAY-MISS-SETTLE" && d.Category == "MissingSettlementRecord" && d.SettlementAmount is null);
        Assert.DoesNotContain(report.Discrepancies, d => d.Reference == "PAY-OTHER-BILLER");
    }

    [Theory]
    [InlineData("")]
    [InlineData("WrongHeader,Amount\nPAY-1,10.00")]
    [InlineData("ExternalPaymentReference,Amount\nPAY-1,-5.00")]
    [InlineData("ExternalPaymentReference,Amount\n,10.00")]
    public async Task ReconcileAsync_rejects_invalid_csv_content(string csv)
    {
        await using var fixture = await ReconciliationFixture.CreateAsync();
        var date = new DateOnly(2026, 12, 18);

        if (string.IsNullOrWhiteSpace(csv))
            await Assert.ThrowsAsync<ArgumentException>(() => fixture.Service.ReconcileAsync(1, date, "bad.csv", csv));
        else
            await Assert.ThrowsAsync<FormatException>(() => fixture.Service.ReconcileAsync(1, date, "bad.csv", csv));
    }

    private sealed class FakeReconciliationPaymentReader : IReconciliationPaymentReader
    {
        public IReadOnlyList<ReconciliationPaymentSnapshot> Records { get; set; } = [];

        public Task<IReadOnlyList<ReconciliationPaymentSnapshot>> GetForReconciliationAsync(
            DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken = default)
            => Task.FromResult(Records);
    }

    private sealed class ReconciliationFixture : IAsyncDisposable
    {
        private readonly SqliteConnection _connection;
        private readonly ReconciliationDbContext _db;
        public ReconciliationDbContext Database => _db;

        public FakeReconciliationPaymentReader PaymentReader { get; } = new();
        public ReconciliationService Service { get; }

        private ReconciliationFixture(SqliteConnection connection, ReconciliationDbContext db)
        {
            _connection = connection;
            _db = db;
            Service = new ReconciliationService(PaymentReader, new EfSettlementReportRepository(db), TimeProvider.System);
        }

        public static async Task<ReconciliationFixture> CreateAsync()
        {
            var connection = new SqliteConnection("DataSource=:memory:");
            await connection.OpenAsync();
            var options = new DbContextOptionsBuilder<ReconciliationDbContext>().UseSqlite(connection).Options;
            var db = new ReconciliationDbContext(options);
            await db.Database.EnsureCreatedAsync();
            return new ReconciliationFixture(connection, db);
        }

        public async ValueTask DisposeAsync()
        {
            await _db.DisposeAsync();
            await _connection.DisposeAsync();
        }
    }
}
