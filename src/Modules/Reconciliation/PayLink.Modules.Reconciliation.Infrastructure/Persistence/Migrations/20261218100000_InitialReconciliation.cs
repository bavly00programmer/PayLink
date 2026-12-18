using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace PayLink.Modules.Reconciliation.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ReconciliationDbContext))]
[Migration("20261218100000_InitialReconciliation")]
public sealed class InitialReconciliation : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema("reconciliation");
        migrationBuilder.CreateTable(name: "settlement_reports", schema: "reconciliation", columns: table => new
        {
            Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
            BillerServiceId = table.Column<int>(type: "int", nullable: false),
            SettlementDate = table.Column<DateTime>(type: "date", nullable: false),
            FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
            ProcessedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
            SettlementRecordCount = table.Column<int>(type: "int", nullable: false),
            MatchedCount = table.Column<int>(type: "int", nullable: false),
            SettledVolume = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false)
        }, constraints: table => table.PrimaryKey("PK_settlement_reports", x => x.Id));

        migrationBuilder.CreateTable(name: "settlement_discrepancies", schema: "reconciliation", columns: table => new
        {
            Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
            ReportId = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
            ExternalPaymentReference = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
            SettlementAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
            InternalAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: true),
            Category = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
            InternalStatus = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: true),
            Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false)
        }, constraints: table =>
        {
            table.PrimaryKey("PK_settlement_discrepancies", x => x.Id);
            table.ForeignKey("FK_settlement_discrepancies_settlement_reports_ReportId", x => x.ReportId,
                principalTable: "settlement_reports", principalColumn: "Id", principalSchema: "reconciliation", onDelete: ReferentialAction.Cascade);
        });
        migrationBuilder.CreateIndex("IX_settlement_discrepancies_ReportId", "settlement_discrepancies", "ReportId", schema: "reconciliation");
        migrationBuilder.CreateIndex("IX_settlement_reports_BillerServiceId_SettlementDate", "settlement_reports", new[] { "BillerServiceId", "SettlementDate" }, schema: "reconciliation");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("settlement_discrepancies", "reconciliation");
        migrationBuilder.DropTable("settlement_reports", "reconciliation");
    }
}
