using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.EntityFrameworkCore.Migrations.Operations;
using PayLink.Modules.Audit.Application.Auditing;
using PayLink.Modules.Audit.Infrastructure.Persistence;
using PayLink.Modules.Audit.Infrastructure.Persistence.Migrations;

namespace PayLink.Tests.Audit;

public sealed class AuditLoggerTests
{
    [Fact]
    public async Task LogAsync_persists_trimmed_audit_entry()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AuditDbContext>().UseSqlite(connection).Options;
        await using var db = new AuditDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var logger = new EfAuditLogger(db);
        var occurredAt = new DateTimeOffset(2026, 12, 18, 10, 0, 0, TimeSpan.Zero);

        await logger.LogAsync(new AuditEntry(
            "  admin-1  ",
            "  PromotionCreated  ",
            "  Promotion  ",
            "  promo-42  ",
            occurredAt,
            "BillerServiceId=1;Name=Winter"));

        var saved = await db.AuditEntries.SingleAsync();
        Assert.Equal("admin-1", saved.ActorId);
        Assert.Equal("PromotionCreated", saved.Action);
        Assert.Equal("Promotion", saved.EntityType);
        Assert.Equal("promo-42", saved.EntityId);
        Assert.Equal(occurredAt, saved.OccurredAt);
        Assert.Equal("BillerServiceId=1;Name=Winter", saved.Details);
    }

    [Theory]
    [InlineData("", "Action", "Entity", "1")]
    [InlineData("actor", "", "Entity", "1")]
    [InlineData("actor", "Action", "", "1")]
    [InlineData("actor", "Action", "Entity", "")]
    public async Task LogAsync_rejects_missing_required_fields(string actorId, string action, string entityType, string entityId)
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AuditDbContext>().UseSqlite(connection).Options;
        await using var db = new AuditDbContext(options);
        await db.Database.EnsureCreatedAsync();

        var logger = new EfAuditLogger(db);

        await Assert.ThrowsAsync<ArgumentException>(() =>
            logger.LogAsync(new AuditEntry(actorId, action, entityType, entityId, DateTimeOffset.UtcNow)).AsTask());
    }

    [Fact]
    public async Task LogInTransactionAsync_inserts_into_audit_entries_within_transaction()
    {
        await using var connection = new SqliteConnection("DataSource=:memory:");
        await connection.OpenAsync();
        await using (var setup = connection.CreateCommand())
        {
            setup.CommandText = """
                ATTACH DATABASE ':memory:' AS audit;
                CREATE TABLE audit.audit_entries (
                    Id INTEGER PRIMARY KEY AUTOINCREMENT,
                    ActorId TEXT NOT NULL,
                    Action TEXT NOT NULL,
                    EntityType TEXT NOT NULL,
                    EntityId TEXT NOT NULL,
                    OccurredAt TEXT NOT NULL,
                    Details TEXT NULL
                );
                """;
            await setup.ExecuteNonQueryAsync();
        }

        var options = new DbContextOptionsBuilder<AuditDbContext>().UseSqlite(connection).Options;
        await using var db = new AuditDbContext(options);
        var logger = new EfAuditLogger(db);

        await using var tx = await connection.BeginTransactionAsync();
        await logger.LogInTransactionAsync(
            connection,
            tx,
            new AuditEntry("admin-2", "WalletCredited", "Wallet", "w-1", DateTimeOffset.UtcNow, "Amount=50.00"));
        await tx.CommitAsync();

        await using var verify = connection.CreateCommand();
        verify.CommandText = "SELECT COUNT(*) FROM audit.audit_entries WHERE ActorId = 'admin-2' AND Action = 'WalletCredited';";
        var count = Convert.ToInt32(await verify.ExecuteScalarAsync());
        Assert.Equal(1, count);
    }

    [Fact]
    public void InitialAudit_migration_enforces_append_only_trigger()
    {
        var migration = new InitialAudit();
        var builder = new MigrationBuilder("Microsoft.EntityFrameworkCore.SqlServer");
        typeof(InitialAudit)
            .GetMethod("Up", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(migration, [builder]);

        var sqlOps = builder.Operations.OfType<SqlOperation>()
            .Select(op => op.Sql)
            .ToArray();

        Assert.Contains(sqlOps, sql =>
            sql!.Contains("TR_audit_entries_immutable", StringComparison.Ordinal)
            && sql.Contains("INSTEAD OF UPDATE, DELETE", StringComparison.Ordinal)
            && sql.Contains("Audit entries are append-only.", StringComparison.Ordinal));
    }
}
