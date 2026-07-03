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
                "winwork.db");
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
}
