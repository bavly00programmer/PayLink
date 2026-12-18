using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PaymentProcessingDbContext))]
[Migration("20261218110000_AddRefundRequests")]
public sealed class AddRefundRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.CreateTable(name: "refund_requests", schema: "paymentprocessing", columns: table => new
        {
            Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
            PaymentReference = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
            CustomerId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
            Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
            DisputeReason = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: false),
            Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
            RequestedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
            ApprovedBy = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: true),
            ApprovalRationale = table.Column<string>(type: "nvarchar(2000)", maxLength: 2000, nullable: true),
            ApprovedAtUtc = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true)
        }, constraints: table => table.PrimaryKey("PK_refund_requests", x => x.Id));
        migrationBuilder.CreateIndex("IX_refund_requests_PaymentReference", "refund_requests", "PaymentReference", schema: "paymentprocessing", unique: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropTable("refund_requests", "paymentprocessing");
}
