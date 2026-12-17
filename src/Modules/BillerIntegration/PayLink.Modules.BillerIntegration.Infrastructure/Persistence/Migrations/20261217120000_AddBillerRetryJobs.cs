using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace PayLink.Modules.BillerIntegration.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class AddBillerRetryJobs : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "biller_retry_jobs",
                schema: "billerintegration",
                columns: table => new
                {
                    Id = table.Column<Guid>(type: "uniqueidentifier", nullable: false),
                    PaymentReference = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    BillerCode = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    CustomerInputJson = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    AttemptCount = table.Column<int>(type: "int", nullable: false),
                    NextAttemptAt = table.Column<long>(type: "bigint", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    CreatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                    UpdatedAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: true),
                    LastError = table.Column<string>(type: "nvarchar(1024)", maxLength: 1024, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_biller_retry_jobs", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_biller_retry_jobs_PaymentReference",
                schema: "billerintegration",
                table: "biller_retry_jobs",
                column: "PaymentReference",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_biller_retry_jobs_Status_NextAttemptAt",
                schema: "billerintegration",
                table: "biller_retry_jobs",
                columns: new[] { "Status", "NextAttemptAt" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "biller_retry_jobs",
                schema: "billerintegration");
        }
    }
}
