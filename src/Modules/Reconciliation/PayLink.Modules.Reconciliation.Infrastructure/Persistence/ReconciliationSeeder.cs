using Microsoft.EntityFrameworkCore;
using PayLink.Modules.Reconciliation.Domain.Reconciliation;

namespace PayLink.Modules.Reconciliation.Infrastructure.Persistence;

public static class ReconciliationSeeder
{
    public static async Task SeedAsync(
        ReconciliationDbContext db,
        IReadOnlyList<int> billerServiceIds,
        CancellationToken cancellationToken = default)
    {
        if (billerServiceIds.Count == 0 || await db.Reports.AnyAsync(cancellationToken))
        {
            return;
        }

        var now = DateTimeOffset.UtcNow;
        var today = DateOnly.FromDateTime(now.UtcDateTime);
        var s1 = billerServiceIds[0];
        var s2 = billerServiceIds.Count > 1 ? billerServiceIds[1] : s1;

        var report1 = SettlementReport.Create(
            s1,
            today.AddDays(-2),
            "electroco-settlement-01.csv",
            now.AddDays(-2),
            records: 12,
            matched: 12,
            volume: 3450.00m,
            discrepancies: []);

        var report2 = SettlementReport.Create(
            s2,
            today.AddDays(-1),
            "aquaco-settlement-02.csv",
            now.AddDays(-1),
            records: 8,
            matched: 7,
            volume: 1120.50m,
            discrepancies:
            [
                SettlementDiscrepancy.Create("EXT-AQUA-9042", 180.00m, 150.00m, "AmountMismatch", "Completed")
            ]);

        db.Reports.AddRange(report1, report2);
        await db.SaveChangesAsync(cancellationToken);
    }
}
