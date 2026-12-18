namespace PayLink.Modules.Reconciliation.Domain.Reconciliation;

public enum DiscrepancyStatus { RequiresSupportReview }

public sealed class SettlementReport
{
    private SettlementReport() { }
    public Guid Id { get; private set; }
    public int BillerServiceId { get; private set; }
    public DateOnly SettlementDate { get; private set; }
    public string FileName { get; private set; } = string.Empty;
    public DateTimeOffset ProcessedAtUtc { get; private set; }
    public int SettlementRecordCount { get; private set; }
    public int MatchedCount { get; private set; }
    public decimal SettledVolume { get; private set; }
    public List<SettlementDiscrepancy> Discrepancies { get; private set; } = [];

    public static SettlementReport Create(int billerServiceId, DateOnly date, string fileName,
        DateTimeOffset processedAtUtc, int records, int matched, decimal volume,
        IEnumerable<SettlementDiscrepancy> discrepancies)
    {
        if (billerServiceId <= 0) throw new ArgumentOutOfRangeException(nameof(billerServiceId));
        if (string.IsNullOrWhiteSpace(fileName)) throw new ArgumentException("File name is required.", nameof(fileName));
        if (records < 0 || matched < 0 || matched > records) throw new ArgumentOutOfRangeException(nameof(records));
        if (volume < 0m) throw new ArgumentOutOfRangeException(nameof(volume));
        return new SettlementReport
        {
            Id = Guid.NewGuid(),
            BillerServiceId = billerServiceId,
            SettlementDate = date,
            FileName = fileName.Trim(),
            ProcessedAtUtc = processedAtUtc.ToUniversalTime(),
            SettlementRecordCount = records,
            MatchedCount = matched,
            SettledVolume = decimal.Round(volume, 2),
            Discrepancies = discrepancies.ToList()
        };
    }
}

public sealed class SettlementDiscrepancy
{
    private SettlementDiscrepancy() { }
    public Guid Id { get; private set; }
    public Guid ReportId { get; private set; }
    public string ExternalPaymentReference { get; private set; } = string.Empty;
    public decimal? SettlementAmount { get; private set; }
    public decimal? InternalAmount { get; private set; }
    public string Category { get; private set; } = string.Empty;
    public string? InternalStatus { get; private set; }
    public DiscrepancyStatus Status { get; private set; }

    public static SettlementDiscrepancy Create(string reference, decimal? settlementAmount,
        decimal? internalAmount, string category, string? internalStatus = null)
    {
        if (string.IsNullOrWhiteSpace(reference)) throw new ArgumentException("Reference is required.", nameof(reference));
        if (string.IsNullOrWhiteSpace(category)) throw new ArgumentException("Category is required.", nameof(category));
        return new SettlementDiscrepancy
        {
            Id = Guid.NewGuid(),
            ExternalPaymentReference = reference.Trim(),
            SettlementAmount = settlementAmount,
            InternalAmount = internalAmount,
            Category = category.Trim(),
            InternalStatus = internalStatus,
            Status = DiscrepancyStatus.RequiresSupportReview
        };
    }
}
