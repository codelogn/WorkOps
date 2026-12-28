using Microsoft.Data.Sqlite;
using WinWork.Core.Interfaces;

namespace WorkOps.Mac.Tests;

[CollectionDefinition("Mac LAN listener", DisableParallelization = true)]
public class MacLanCollection { }

[Collection("Mac LAN listener")]
public class ConflictResolutionTests
{
    [Theory]
    [InlineData(ConflictResolution.KeepServer)]
    [InlineData(ConflictResolution.KeepClient)]
    public async Task MacConflicts_RealHttps_ResolveAndResyncChosenVersion(ConflictResolution resolution)
    {
        var directory = Path.Combine(Path.GetTempPath(), "WorkOps-Conflict-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            var process = new FakeProcess();
            using var host = new MacWorkspace(Path.Combine(directory, "host.db"), new FakeProcess());
            using var client = new MacWorkspace(Path.Combine(directory, "client.db"), process);
            await host.InitializeAsync(); await client.InitializeAsync();
            await host.PeerSync.RestoreAsync(); await client.PeerSync.RestoreAsync();
            await MacPairing.ShareAsync(host);
            await MacPairing.PairAsync(host, client, process);
            var original = await host.SaveTodoAsync(0, "Original", null, null, null, "", false, 30, 0);
            await client.PeerSync.SyncNowAsync();
            var copy = (await client.ReadLibraryAsync()).Single(l => l.Name == "Original");
            await host.SaveTodoAsync(original.Id, "Host changed", "Completed", null, null, "", false, 30, 0);
            await client.SaveTodoAsync(copy.Id, "Client changed", "In Progress", null, null, "", false, 30, 0);
            await client.PeerSync.SyncNowAsync();
            var conflict = Assert.Single(await client.PeerSync.ReadConflictsAsync());
            Assert.Contains("Host changed", conflict.ServerData); Assert.Contains("Client changed", conflict.ClientData);
            await client.PeerSync.ResolveConflictAsync(conflict, resolution);
            Assert.Empty(await client.PeerSync.ReadConflictsAsync());
            await client.PeerSync.SyncNowAsync();
            Assert.StartsWith("Up to date", client.PeerSync.Status);
            var chosen = resolution == ConflictResolution.KeepServer ? "Host changed" : "Client changed";
            Assert.Contains(await host.ReadLibraryAsync(), l => l.Id == original.Id && l.Name == chosen);
            Assert.Contains(await client.ReadLibraryAsync(), l => l.Id == copy.Id && l.Name == chosen);
        }
        finally { SqliteConnection.ClearAllPools(); Directory.Delete(directory, true); }
    }
}
