using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PaymentProcessingDbContext))]
[Migration("20261218120000_AddPaymentFailureReason")]
public sealed class AddPaymentFailureReason : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
        => migrationBuilder.AddColumn<string>(name: "FailureReason", schema: "paymentprocessing", table: "payments",
            type: "nvarchar(512)", maxLength: 512, nullable: true);

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.DropColumn(name: "FailureReason", schema: "paymentprocessing", table: "payments");
}
