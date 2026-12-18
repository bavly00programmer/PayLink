using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PaymentProcessingDbContext))]
[Migration("20261218130000_AddRefundRejection")]
public sealed class AddRefundRejection : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(name: "RejectedBy", schema: "paymentprocessing", table: "refund_requests",
            type: "nvarchar(450)", maxLength: 450, nullable: true);
        migrationBuilder.AddColumn<string>(name: "RejectionRationale", schema: "paymentprocessing", table: "refund_requests",
            type: "nvarchar(2000)", maxLength: 2000, nullable: true);
        migrationBuilder.AddColumn<DateTimeOffset>(name: "RejectedAtUtc", schema: "paymentprocessing", table: "refund_requests",
            type: "datetimeoffset", nullable: true);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "RejectedBy", schema: "paymentprocessing", table: "refund_requests");
        migrationBuilder.DropColumn(name: "RejectionRationale", schema: "paymentprocessing", table: "refund_requests");
        migrationBuilder.DropColumn(name: "RejectedAtUtc", schema: "paymentprocessing", table: "refund_requests");
    }
}
