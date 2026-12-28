using Microsoft.EntityFrameworkCore;
using WinWork.Core.Services;
using WinWork.Data;
using WinWork.Data.Repositories;
using WinWork.Models;
using static WinWork.Core.Tests.PeerSync.PeerCodePairingIntegrationTests;

namespace WinWork.Core.Tests.Data;

/// <summary>What the Windows app does on a PC that never ran WorkOps before.</summary>
public sealed class NewDatabaseTests : IDisposable
{
    private readonly string _path = Path.Combine(Path.GetTempPath(), $"workops_new_{Guid.NewGuid():N}.db");
    private WinWorkDbContext Open() => new(new DbContextOptionsBuilder<WinWorkDbContext>().UseSqlite("Data Source=" + _path).Options);

    [Fact]
    public async Task InitializeDatabaseAsync_BrandNew_HasEveryTableOfTheModel()
    {
        await using var db = Open();
        await DatabaseConfiguration.InitializeDatabaseAsync(db, DatabaseInitOptions.Full);
        var tables = await Tables(db);
        var expected = db.Model.GetEntityTypes().Select(e => e.GetTableName()!).Distinct().Order().ToArray();
        Assert.Empty(expected.Except(tables));
    }

    [Fact]
    public async Task Pair_BrandNewWindowsPc_JoinsAndSyncsBothWays()
    {
        await using var host = await Device.Create("Mac");
        await using var pc = await Device.Create("New PC", db => DatabaseConfiguration.InitializeDatabaseAsync(db, DatabaseInitOptions.Full));
        await host.Share();
        await host.Add(new Link { Name = "from mac", Url = "https://mac.example" });
        await pc.Add(new Link { Name = "from new pc", Url = "https://pc.example" });
        await Pair(pc, host);
        var result = await pc.Client.SyncNowAsync();
        Assert.True(result.Success, string.Join("\n", result.Errors));
        Assert.Contains("from mac", await pc.Names());
        Assert.Contains("from new pc", await host.Names());
    }

    /// <summary>A PC set up with revision 6 has the gap already; starting the update has to close it and keep its items.</summary>
    [Fact]
    public async Task ApplyUpgradeAsync_DatabaseMadeByRevision6_GetsItsMissingTablesAndKeepsItsItems()
    {
        string[] missing = ["SyncTrackingEntries", "LinkRuleActions", "LinkRules", "AppVersions", "InstanceVersions", "AppSpecificSettings"];
        await using (var db = Open())
        {
            await DatabaseConfiguration.InitializeDatabaseAsync(db, DatabaseInitOptions.Full);
#pragma warning disable EF1002 // Fixed names above.
            foreach (var table in missing) await db.Database.ExecuteSqlRawAsync($"DROP TABLE \"{table}\"");
#pragma warning restore EF1002
            db.SkipSyncTracking = true;
            db.Links.Add(new Link { Name = "kept" });
            await db.SaveChangesAsync();
            await Settings(db).SetSettingAsync("App.SchemaRevision", 6);
        }
        await using (var db = Open())
        {
            var service = new StartupUpgradeService(Microsoft.Extensions.Logging.Abstractions.NullLogger<StartupUpgradeService>.Instance);
            var result = await service.ApplyUpgradeAsync(db, Settings(db), BackupGateChoice.ContinueWithoutBackup, null);
            Assert.True(result.Success, result.ErrorMessage);
            Assert.Empty(missing.Except(await Tables(db)));
            Assert.Equal("kept", (await db.Links.SingleAsync(l => l.Name == "kept")).Name);
            (await db.Links.SingleAsync(l => l.Name == "kept")).Notes = "edited after the update";
            await db.SaveChangesAsync();
            Assert.Equal(SyncStatus.NewLocal, (await db.SyncTrackingEntries.SingleAsync(e => e.EntityType == "link")).Status);
        }
    }

    private static SettingsService Settings(WinWorkDbContext db) => new(new SettingsRepository(db));
    private static async Task<string[]> Tables(WinWorkDbContext db) =>
        await db.Database.SqlQueryRaw<string>("SELECT name AS Value FROM sqlite_master WHERE type='table'").ToArrayAsync();

    public void Dispose() { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); File.Delete(_path); }
}
