using Microsoft.EntityFrameworkCore;
using WinWork.Data;

namespace WinWork.Core.Tests.Data;

public class EnsureSchemaUpdatesIntegrationTests
{
    [Fact]
    public async Task EnsureSchemaUpdatesAsync_UserDatabasePath_NoFailures()
    {
        var dbPath = Environment.GetEnvironmentVariable("WINWORK_TEST_DB");
        if (string.IsNullOrWhiteSpace(dbPath) || !File.Exists(dbPath))
        {
            dbPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "WinWork",
                "workops.db");
        }

        if (!File.Exists(dbPath))
            return; // skip when no DB available

        var options = new DbContextOptionsBuilder<WinWorkDbContext>()
            .UseSqlite($"Data Source={dbPath}")
            .Options;

        await using var context = new WinWorkDbContext(options);
        var result = await DatabaseConfiguration.EnsureSchemaUpdatesAsync(context);

        var failures = result.Steps.Where(s => !s.Success && !s.Skipped).ToList();
        Assert.True(failures.Count == 0,
            "Schema update failures: " + string.Join("; ", failures.Select(f => $"{f.StepName}: {f.ErrorMessage}")));
    }

    [Fact]
    public async Task ReconcileMissingColumnsAsync_AddsModelColumnsMissingFromLegacyTable()
    {
        // Reproduces the fresh-install scenario (WW-2002): the frozen InitialCreate
        // migration created a Links table that predates newer model properties such
        // as IsFavorite, so those columns are physically absent. The reconciler must
        // add them so indexing and runtime queries succeed.
        var dbPath = Path.Combine(Path.GetTempPath(), $"winwork_reconcile_{Guid.NewGuid():N}.db");

        try
        {
            var options = new DbContextOptionsBuilder<WinWorkDbContext>()
                .UseSqlite($"Data Source={dbPath}")
                .Options;

            await using (var context = new WinWorkDbContext(options))
            {
                // Create a legacy Links table intentionally missing IsFavorite.
                await context.Database.ExecuteSqlRawAsync(@"
                    CREATE TABLE Links (
                        Id INTEGER PRIMARY KEY AUTOINCREMENT,
                        Name TEXT NOT NULL,
                        Type INTEGER NOT NULL,
                        SortOrder INTEGER NOT NULL DEFAULT 0,
                        CreatedAt TEXT NOT NULL DEFAULT (datetime('now')),
                        UpdatedAt TEXT NOT NULL DEFAULT (datetime('now')),
                        AccessCount INTEGER NOT NULL DEFAULT 0,
                        IsExpanded INTEGER NOT NULL DEFAULT 0,
                        IsSelected INTEGER NOT NULL DEFAULT 0,
                        IsHotclick INTEGER NOT NULL DEFAULT 0,
                        IsWinStartEnabled INTEGER NOT NULL DEFAULT 0,
                        RecurrenceKind INTEGER NOT NULL DEFAULT 0,
                        NotifyBeforeMinutes INTEGER NOT NULL DEFAULT 0,
                        EnableReminder INTEGER NOT NULL DEFAULT 0,
                        MinutesInterval INTEGER NOT NULL DEFAULT 0,
                        NotificationType INTEGER NOT NULL DEFAULT 0
                    );");

                Assert.False(await ColumnExistsAsync(context, "Links", "IsFavorite"),
                    "Precondition: IsFavorite should not exist yet.");

                var added = await DatabaseConfiguration.ReconcileMissingColumnsAsync(context);

                Assert.True(added > 0, "Reconciler should have added missing columns.");
                Assert.True(await ColumnExistsAsync(context, "Links", "IsFavorite"),
                    "IsFavorite column should exist after reconciliation.");

                // Creating the index that previously failed must now succeed.
                await context.Database.ExecuteSqlRawAsync(
                    "CREATE INDEX IF NOT EXISTS IX_Links_IsFavorite ON Links (IsFavorite);");

                // Running the reconciler again is a no-op (idempotent).
                var addedSecond = await DatabaseConfiguration.ReconcileMissingColumnsAsync(context);
                Assert.Equal(0, addedSecond);
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            try { if (File.Exists(dbPath)) File.Delete(dbPath); } catch { }
        }
    }

    private static async Task<bool> ColumnExistsAsync(WinWorkDbContext context, string table, string column)
    {
        var connection = context.Database.GetDbConnection();
        var opened = false;
        if (connection.State != System.Data.ConnectionState.Open)
        {
            await connection.OpenAsync();
            opened = true;
        }

        try
        {
            await using var cmd = connection.CreateCommand();
            cmd.CommandText = $"PRAGMA table_info(\"{table}\");";
            await using var reader = await cmd.ExecuteReaderAsync();
            while (await reader.ReadAsync())
            {
                if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
            return false;
        }
        finally
        {
            if (opened)
                await connection.CloseAsync();
        }
    }
}
