using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

#pragma warning disable CA1814 // Prefer jagged arrays over multidimensional

namespace PayLink.Modules.BillerCatalog.Infrastructure.Persistence.Migrations
{
    /// <inheritdoc />
    public partial class InitialBillerCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "billercatalog");

            migrationBuilder.CreateTable(
                name: "billers",
                schema: "billercatalog",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Code = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_billers", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "biller_services",
                schema: "billercatalog",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BillerId = table.Column<int>(type: "int", nullable: false),
                    Code = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    Name = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    FeeCategory = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    IntegrationMode = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    MinAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    MaxAmount = table.Column<decimal>(type: "decimal(18,2)", precision: 18, scale: 2, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_biller_services", x => x.Id);
                    table.ForeignKey(
                        name: "FK_biller_services_billers_BillerId",
                        column: x => x.BillerId,
                        principalSchema: "billercatalog",
                        principalTable: "billers",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "required_input_fields",
                schema: "billercatalog",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BillerServiceId = table.Column<int>(type: "int", nullable: false),
                    FieldName = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                    DataType = table.Column<string>(type: "nvarchar(32)", maxLength: 32, nullable: false),
                    IsRequired = table.Column<bool>(type: "bit", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_required_input_fields", x => x.Id);
                    table.ForeignKey(
                        name: "FK_required_input_fields_biller_services_BillerServiceId",
                        column: x => x.BillerServiceId,
                        principalSchema: "billercatalog",
                        principalTable: "biller_services",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.InsertData(
                schema: "billercatalog",
                table: "billers",
                columns: new[] { "Id", "Code", "IsActive", "Name" },
                values: new object[,]
                {
                    { 1, "ELECTROCO", true, "ElectroCo" },
                    { 2, "AQUACO", true, "AquaCo" },
                    { 3, "TOPUPNET", true, "TopUpNet" },
                    { 4, "NETCO", true, "NetCo" }
                });

            migrationBuilder.InsertData(
                schema: "billercatalog",
                table: "biller_services",
                columns: new[] { "Id", "BillerId", "Code", "FeeCategory", "IntegrationMode", "IsActive", "MaxAmount", "MinAmount", "Name" },
                values: new object[,]
                {
                    { 1, 1, "ELECTRO_BILL", "Electricity", "LiveSync", true, 10000.00m, 10.00m, "Electricity Bill" },
                    { 2, 2, "AQUA_BILL", "Water", "LiveSync", true, 10000.00m, 10.00m, "Water Bill" },
                    { 3, 3, "TOPUP_MOBILE", "MobileTopUp", "LiveAsync", true, 1000.00m, 5.00m, "Mobile Top-Up" },
                    { 4, 4, "NETCO_BILL", "Internet", "Batch", true, 5000.00m, 20.00m, "Internet Bill" }
                });

            migrationBuilder.InsertData(
                schema: "billercatalog",
                table: "required_input_fields",
                columns: new[] { "Id", "BillerServiceId", "DataType", "DisplayName", "FieldName", "IsRequired" },
                values: new object[,]
                {
                    { 1, 1, "string", "Meter Number", "MeterNumber", true },
                    { 2, 2, "string", "Account Number", "AccountNumber", true },
                    { 3, 3, "phone", "Mobile Number", "MobileNumber", true },
                    { 4, 4, "string", "Account Number", "AccountNumber", true }
                });

            migrationBuilder.CreateIndex(
                name: "IX_biller_services_BillerId",
                schema: "billercatalog",
                table: "biller_services",
                column: "BillerId");

            migrationBuilder.CreateIndex(
                name: "IX_biller_services_Code",
                schema: "billercatalog",
                table: "biller_services",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_billers_Code",
                schema: "billercatalog",
                table: "billers",
                column: "Code",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_required_input_fields_BillerServiceId_FieldName",
                schema: "billercatalog",
                table: "required_input_fields",
                columns: new[] { "BillerServiceId", "FieldName" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "required_input_fields",
                schema: "billercatalog");

            migrationBuilder.DropTable(
                name: "biller_services",
                schema: "billercatalog");

            migrationBuilder.DropTable(
                name: "billers",
                schema: "billercatalog");
        }
    }
}
