using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace PayLink.Modules.FeesAndCommissions.Infrastructure.Persistence.Migrations;

[DbContext(typeof(FeesAndCommissionsDbContext))]
[Migration("20261218010000_InitialFeesAndCommissions")]
public sealed class InitialFeesAndCommissions : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema("feesandcommissions");

        migrationBuilder.CreateTable(
            name: "promotions", schema: "feesandcommissions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                BillerServiceId = table.Column<int>(type: "int", nullable: false),
                Name = table.Column<string>(type: "nvarchar(120)", maxLength: 120, nullable: false),
                StartsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                EndsAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                IsEnabled = table.Column<bool>(type: "bit", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_promotions", x => x.Id));

        migrationBuilder.CreateTable(
            name: "agent_commissions", schema: "feesandcommissions",
            columns: table => new
            {
                Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                PaymentReference = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                AgentId = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                ServiceFee = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                Amount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                DecisionReason = table.Column<string>(type: "nvarchar(250)", maxLength: 250, nullable: true),
                UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false)
            },
            constraints: table => table.PrimaryKey("PK_agent_commissions", x => x.Id));

        migrationBuilder.CreateIndex("IX_promotions_BillerServiceId_IsEnabled_StartsAt_EndsAt", "promotions", new[] { "BillerServiceId", "IsEnabled", "StartsAt", "EndsAt" }, schema: "feesandcommissions");
        migrationBuilder.CreateIndex("IX_agent_commissions_PaymentReference", "agent_commissions", "PaymentReference", schema: "feesandcommissions", unique: true);
        migrationBuilder.CreateIndex("IX_agent_commissions_AgentId_UpdatedAt", "agent_commissions", new[] { "AgentId", "UpdatedAt" }, schema: "feesandcommissions");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.DropTable("agent_commissions", "feesandcommissions");
        migrationBuilder.DropTable("promotions", "feesandcommissions");
    }
}
