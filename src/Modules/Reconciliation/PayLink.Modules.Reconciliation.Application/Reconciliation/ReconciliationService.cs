using System.Globalization;
using PayLink.Modules.PaymentProcessing.Application.Payments;
using PayLink.Modules.Reconciliation.Domain.Reconciliation;

namespace PayLink.Modules.Reconciliation.Application.Reconciliation;

public sealed record SettlementReportDto(Guid Id, int BillerServiceId, DateOnly SettlementDate,
    string FileName, int SettlementRecordCount, int MatchedCount, decimal SettledVolume,
    IReadOnlyList<SettlementDiscrepancyDto> Discrepancies);
public sealed record SettlementDiscrepancyDto(string Reference, decimal? SettlementAmount,
    decimal? InternalAmount, string Category, string? InternalStatus, string Status);

public interface ISettlementReportRepository
{
    Task AddAsync(SettlementReport report, CancellationToken cancellationToken = default);
    Task<SettlementReport?> FindAsync(Guid id, CancellationToken cancellationToken = default);
}

public interface ISettlementJobRepository
{
    Task AddAsync(SettlementJob job, CancellationToken cancellationToken = default);
    Task<SettlementJob?> FindAsync(Guid id, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<SettlementJob>> ListRecentAsync(int limit = 20, CancellationToken cancellationToken = default);
    Task SaveAsync(CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Guid>> PendingAsync(CancellationToken cancellationToken = default);
}

public sealed record SettlementJobDto(Guid Id, string Status, Guid? ReportId, string? Error);
public sealed record SettlementJobSummaryDto(Guid Id, int BillerServiceId, DateOnly SettlementDate,
    string FileName, DateTimeOffset SubmittedAtUtc, string Status, Guid? ReportId, string? Error);

public sealed class SettlementSubmissionService(ISettlementJobRepository jobs,
    PayLink.BuildingBlocks.Contracts.IIntegrationEventPublisher events, TimeProvider clock)
{
    public async Task<SettlementJobDto> SubmitAsync(int serviceId, DateOnly date, string fileName, string csv,
        CancellationToken cancellationToken = default)
    {
        var job = SettlementJob.Create(serviceId, date, fileName, csv, clock.GetUtcNow());
        await jobs.AddAsync(job, cancellationToken);
        await events.PublishAsync(new PayLink.BuildingBlocks.Contracts.SettlementFileSubmittedIntegrationEvent(job.Id, clock.GetUtcNow()), cancellationToken);
        return ToDto(job);
    }

    public async Task<SettlementJobDto?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var job = await jobs.FindAsync(id, cancellationToken);
        return job is null ? null : ToDto(job);
    }

    public async Task<IReadOnlyList<SettlementJobSummaryDto>> ListRecentAsync(int limit = 20,
        CancellationToken cancellationToken = default)
    {
        var clampedLimit = Math.Clamp(limit, 1, 100);
        var recent = await jobs.ListRecentAsync(clampedLimit, cancellationToken);
        return recent.Select(ToSummaryDto).ToArray();
    }

    private static SettlementJobDto ToDto(SettlementJob job) => new(job.Id, job.Status.ToString(), job.ReportId, job.Error);
    private static SettlementJobSummaryDto ToSummaryDto(SettlementJob job) => new(
        job.Id, job.BillerServiceId, job.SettlementDate, job.FileName,
        job.SubmittedAtUtc, job.Status.ToString(), job.ReportId, job.Error);
}

public sealed class SettlementJobProcessor(ISettlementJobRepository jobs, ISettlementReportRepository reports,
    ReconciliationService reconciliation)
{
    public async Task ProcessAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var job = await jobs.FindAsync(id, cancellationToken);
        if (job is null || job.Status != SettlementJobStatus.Pending) return;
        // A report with the job ID makes a restart after report persistence safe.
        if (await reports.FindAsync(id, cancellationToken) is null)
        {
            try
            {
                await reconciliation.ReconcileAsync(job.BillerServiceId, job.SettlementDate, job.FileName,
                    job.CsvContent, cancellationToken, id);
            }
            catch (Exception ex) when (ex is ArgumentException or FormatException)
            {
                job.Fail();
                await jobs.SaveAsync(cancellationToken);
                return;
            }
        }
        job.Complete(id);
        await jobs.SaveAsync(cancellationToken);
    }
}

public sealed class ReconciliationService(IReconciliationPaymentReader payments,
    ISettlementReportRepository reports, TimeProvider clock)
{
    public async Task<SettlementReportDto> ReconcileAsync(int billerServiceId, DateOnly settlementDate,
        string fileName, string csv, CancellationToken cancellationToken = default, Guid? reportId = null)
    {
        if (billerServiceId <= 0) throw new ArgumentOutOfRangeException(nameof(billerServiceId));
        if (string.IsNullOrWhiteSpace(csv)) throw new ArgumentException("Settlement CSV content is required.", nameof(csv));
        if (csv.Length > 5_000_000) throw new ArgumentException("Settlement file exceeds the 5 MB limit.", nameof(csv));

        var entries = ParseCsv(csv);
        var start = new DateTimeOffset(settlementDate.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc));
        var end = start.AddDays(1);
        var internalPayments = await payments.GetForReconciliationAsync(start, end, cancellationToken);
        var billerPayments = internalPayments.Where(p => p.BillerServiceId == billerServiceId).ToDictionary(p => p.Reference, StringComparer.OrdinalIgnoreCase);
        var discrepancies = new List<SettlementDiscrepancy>();
        var matchedReferences = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var matched = 0;
        foreach (var entry in entries)
        {
            if (!billerPayments.TryGetValue(entry.Reference, out var internalPayment))
            {
                discrepancies.Add(SettlementDiscrepancy.Create(entry.Reference, entry.Amount, null, "MissingInternalPayment"));
                continue;
            }
            if (!matchedReferences.Add(entry.Reference))
            {
                discrepancies.Add(SettlementDiscrepancy.Create(entry.Reference, entry.Amount, internalPayment.TotalAmount, "DuplicateSettlementReference", internalPayment.Status));
                continue;
            }
            if (internalPayment.Status is "Failed" or "Rejected")
                discrepancies.Add(SettlementDiscrepancy.Create(entry.Reference, entry.Amount, internalPayment.TotalAmount, "InternalPaymentFailed", internalPayment.Status));
            else if (internalPayment.Status != "Completed")
                discrepancies.Add(SettlementDiscrepancy.Create(entry.Reference, entry.Amount, internalPayment.TotalAmount, "InternalPaymentNotCompleted", internalPayment.Status));
            else if (entry.Amount != internalPayment.TotalAmount)
                discrepancies.Add(SettlementDiscrepancy.Create(entry.Reference, entry.Amount, internalPayment.TotalAmount, "AmountMismatch", internalPayment.Status));
            else
                matched++;
        }

        foreach (var payment in billerPayments.Values.Where(p => p.Status == "Completed" && !matchedReferences.Contains(p.Reference)))
            discrepancies.Add(SettlementDiscrepancy.Create(payment.Reference, null, payment.TotalAmount, "MissingSettlementRecord", payment.Status));

        var report = SettlementReport.Create(billerServiceId, settlementDate, fileName, clock.GetUtcNow(),
            entries.Count, matched, entries.Sum(x => x.Amount), discrepancies, reportId);
        await reports.AddAsync(report, cancellationToken);
        return ToDto(report);
    }

    public async Task<SettlementReportDto?> GetAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var report = await reports.FindAsync(id, cancellationToken);
        return report is null ? null : ToDto(report);
    }

    private static SettlementReportDto ToDto(SettlementReport report) => new(report.Id, report.BillerServiceId,
        report.SettlementDate, report.FileName, report.SettlementRecordCount, report.MatchedCount,
        report.SettledVolume, report.Discrepancies.Select(x => new SettlementDiscrepancyDto(
            x.ExternalPaymentReference, x.SettlementAmount, x.InternalAmount, x.Category,
            x.InternalStatus, x.Status.ToString())).ToArray());

    private static List<(string Reference, decimal Amount)> ParseCsv(string content)
    {
        var lines = content.Split(new[] { "\r\n", "\n" }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (lines.Length < 2 || !lines[0].Equals("ExternalPaymentReference,Amount", StringComparison.OrdinalIgnoreCase))
            throw new FormatException("CSV header must be ExternalPaymentReference,Amount.");
        var records = new List<(string, decimal)>();
        foreach (var line in lines.Skip(1))
        {
            var columns = line.Split(',', 2, StringSplitOptions.TrimEntries);
            if (columns.Length != 2 || string.IsNullOrWhiteSpace(columns[0])
                || !decimal.TryParse(columns[1], NumberStyles.Number, CultureInfo.InvariantCulture, out var amount) || amount < 0m)
                throw new FormatException($"Invalid settlement CSV row: {line}");
            records.Add((columns[0], decimal.Round(amount, 2, MidpointRounding.ToEven)));
        }
        return records;
    }
}
