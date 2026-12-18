using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace PayLink.Modules.Audit.Infrastructure.Persistence.Migrations;

[DbContext(typeof(AuditDbContext))]
[Migration("20261218090000_InitialAudit")]
public sealed class InitialAudit : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.EnsureSchema("audit");
        migrationBuilder.CreateTable(
            name: "audit_entries",
            schema: "audit",
            columns: table => new
            {
                Id = table.Column<long>(type: "bigint", nullable: false).Annotation("SqlServer:Identity", "1, 1"),
                ActorId = table.Column<string>(type: "nvarchar(450)", maxLength: 450, nullable: false),
                Action = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                EntityType = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                EntityId = table.Column<string>(type: "nvarchar(128)", maxLength: 128, nullable: false),
                OccurredAt = table.Column<DateTimeOffset>(type: "datetimeoffset", nullable: false),
                Details = table.Column<string>(type: "nvarchar(4000)", maxLength: 4000, nullable: true)
            },
            constraints: table => table.PrimaryKey("PK_audit_entries", x => x.Id));
        migrationBuilder.CreateIndex("IX_audit_entries_ActorId_OccurredAt", "audit_entries", new[] { "ActorId", "OccurredAt" }, schema: "audit");
        migrationBuilder.CreateIndex("IX_audit_entries_EntityType_EntityId_OccurredAt", "audit_entries", new[] { "EntityType", "EntityId", "OccurredAt" }, schema: "audit");
        migrationBuilder.Sql("CREATE OR ALTER TRIGGER audit.TR_audit_entries_immutable ON audit.audit_entries INSTEAD OF UPDATE, DELETE AS BEGIN THROW 51000, 'Audit entries are append-only.', 1; END;");
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("DROP TRIGGER IF EXISTS audit.TR_audit_entries_immutable;");
        migrationBuilder.DropTable(name: "audit_entries", schema: "audit");
    }
}
