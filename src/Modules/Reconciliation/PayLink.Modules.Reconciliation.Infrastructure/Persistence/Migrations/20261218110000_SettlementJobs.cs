using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace PayLink.Modules.Reconciliation.Infrastructure.Persistence.Migrations;

[DbContext(typeof(ReconciliationDbContext))]
[Migration("20261218110000_SettlementJobs")]
public sealed class SettlementJobs : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(name: "settlement_jobs", schema: "reconciliation", columns: table => new
        {
            Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
            BillerServiceId = table.Column<int>(type: "int", nullable: false),
            SettlementDate = table.Column<DateTime>(type: "date", nullable: false),
            FileName = table.Column<string>(type: "nvarchar(260)", maxLength: 260, nullable: false),
            CsvContent = table.Column<string>(type: "nvarchar(max)", nullable: false),
            SubmittedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
            Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
            ReportId = table.Column<Guid>(type: "uniqueidentifier", nullable: true),
            Error = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: true)
        }, constraints: table => table.PrimaryKey("PK_settlement_jobs", x => x.Id));
        migrationBuilder.CreateIndex("IX_settlement_jobs_Status", "settlement_jobs", "Status", schema: "reconciliation");
    }

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.DropTable("settlement_jobs", "reconciliation");
}
