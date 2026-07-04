using Microsoft.EntityFrameworkCore;
using WinWork.Data;

namespace WinWork.Core.Tests.Data;

public class DatabaseInitOptionsTests
{
    [Fact]
    public async Task FastPath_SkipsManualSchemaUpdates()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), "WinWorkFastInit_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);
        var dbPath = Path.Combine(tempDir, "winwork.db");

        try
        {
            var options = new DbContextOptionsBuilder<WinWorkDbContext>()
                .UseSqlite($"Data Source={dbPath}")
                .Options;

            // First run: full init creates DB
            await using (var ctx = new WinWorkDbContext(options))
            {
                await DatabaseConfiguration.InitializeDatabaseAsync(ctx, DatabaseInitOptions.Full);
            }

            // Simulate schema revision already applied
            await using (var ctx = new WinWorkDbContext(options))
            {
                var result = await DatabaseConfiguration.InitializeDatabaseAsync(ctx, DatabaseInitOptions.FastPath);
                Assert.False(result.Steps.Any(s => s.StepName.StartsWith("Links.", StringComparison.Ordinal)));
            }
        }
        finally
        {
            try { Directory.Delete(tempDir, recursive: true); } catch { }
        }
    }
}
