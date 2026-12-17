using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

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
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Code = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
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
                    Name = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: false),
                    Code = table.Column<string>(type: "nvarchar(64)", maxLength: 64, nullable: false),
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
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "required_input_fields",
                schema: "billercatalog",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    BillerServiceId = table.Column<int>(type: "int", nullable: false),
                    FieldName = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    DisplayName = table.Column<string>(type: "nvarchar(150)", maxLength: 150, nullable: false),
                    DataType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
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
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_biller_services_BillerId_Code",
                schema: "billercatalog",
                table: "biller_services",
                columns: new[] { "BillerId", "Code" },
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
