using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PaymentProcessingDbContext))]
[Migration("20261218140000_FilterRefundRequestUniqueIndex")]
public sealed class FilterRefundRequestUniqueIndex : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_refund_requests_PaymentReference",
            schema: "paymentprocessing",
            table: "refund_requests");

        migrationBuilder.CreateIndex(
            name: "IX_refund_requests_PaymentReference",
            schema: "paymentprocessing",
            table: "refund_requests",
            column: "PaymentReference",
            unique: true,
            filter: "Status IN ('PendingApproval', 'Approved')");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropIndex(
            name: "IX_refund_requests_PaymentReference",
            schema: "paymentprocessing",
            table: "refund_requests");

        migrationBuilder.CreateIndex(
            name: "IX_refund_requests_PaymentReference",
            schema: "paymentprocessing",
            table: "refund_requests",
            column: "PaymentReference",
            unique: true);
    }
}
