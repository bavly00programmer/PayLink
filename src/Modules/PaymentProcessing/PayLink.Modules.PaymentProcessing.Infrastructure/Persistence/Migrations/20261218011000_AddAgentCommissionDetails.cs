using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace PayLink.Modules.PaymentProcessing.Infrastructure.Persistence.Migrations;

[DbContext(typeof(PaymentProcessingDbContext))]
[Migration("20261218011000_AddAgentCommissionDetails")]
public sealed class AddAgentCommissionDetails : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.AddColumn<string>(
            name: "AgentId", schema: "paymentprocessing", table: "payments",
            type: "nvarchar(64)", maxLength: 64, nullable: true);
        migrationBuilder.AddColumn<bool>(
            name: "PromotionApplied", schema: "paymentprocessing", table: "payments",
            type: "bit", nullable: false, defaultValue: false);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropColumn(name: "AgentId", schema: "paymentprocessing", table: "payments");
        migrationBuilder.DropColumn(name: "PromotionApplied", schema: "paymentprocessing", table: "payments");
    }
}
