using Microsoft.Data.Sqlite;
using WorkOps.Mac.Sync;

namespace WorkOps.Mac.Tests;

[Collection("Mac LAN listener")]
public sealed class PeerSyncTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "WorkOps-LAN-" + Guid.NewGuid().ToString("N"));
    private string ConfigPath => Path.Combine(_directory, "peer.json");
    public PeerSyncTests() => Directory.CreateDirectory(_directory);
    [Fact]
    public async Task Configuration_RestoresPairingAndPin_WithoutStoringApiKey()
    {
        var config = new MacPeerConfiguration(ConfigPath);
        await config.SetPeerConfigAsync("https://192.168.1.2:47820", "fingerprint", "host-id");
        var restored = new MacPeerConfiguration(ConfigPath);
        await restored.LoadAsync();
        Assert.True(restored.UsePeerSync);
        Assert.Equal("fingerprint", restored.PeerFingerprint);
        Assert.Equal("host-id", restored.PeerInstanceId);
        Assert.Equal(config.ClientId, restored.ClientId);
        Assert.Null(restored.ApiPassword);
        Assert.Equal(WinWork.Core.Interfaces.StorageMode.LocalWithSync, restored.CurrentMode);
    }
    [Fact]
    public async Task Configuration_UnpairPersistsLocalOnly()
    {
        var config = new MacPeerConfiguration(ConfigPath);
        await config.SetPeerConfigAsync("https://192.168.1.2:47820", "pin", "host");
        await config.SetModeAsync(WinWork.Core.Interfaces.StorageMode.LocalOnly);
        var restored = new MacPeerConfiguration(ConfigPath); await restored.LoadAsync();
        Assert.False(restored.UsePeerSync);
        Assert.Null(restored.ApiBaseUrl);
    }
    [Fact]
    public async Task Configuration_InvalidJsonFailsClosed_NotSilentlyReset()
    {
        await File.WriteAllTextAsync(ConfigPath, "broken");
        var config = new MacPeerConfiguration(ConfigPath);
        await Assert.ThrowsAsync<System.Text.Json.JsonException>(config.LoadAsync);
        Assert.False(config.UsePeerSync);
    }
    [Fact]
    public async Task Workspace_WiresPortableManager_DefaultOff_RestoreAndUnpairKeepLibrary()
    {
        using var workspace = new MacWorkspace(Path.Combine(_directory, "workops.db"), new FakeProcess());
        await workspace.InitializeAsync();
        await workspace.SaveQuickNoteAsync("Keep this local note");
        await workspace.PeerSync.RestoreAsync();
        var info = await workspace.PeerSync.GetInfoAsync();
        Assert.False(info.Enabled); Assert.False(info.Running);
        Assert.False(workspace.PeerSync.IsPaired);
        await workspace.PeerSync.SyncNowAsync();
        Assert.Contains("Pair with a device first", workspace.PeerSync.Status);
        await workspace.PeerSync.UnpairAsync();
        Assert.Contains(await workspace.ReadLibraryAsync(), l => l.Notes == "Keep this local note");
        Assert.False((await workspace.PeerSync.GetInfoAsync()).Running);
    }
    [Fact]
    public async Task MacWorkspaces_PairThroughKeychainAdapter_RealHttpsSyncsBothDirectionsAndStopsHost()
    {
        var process = new FakeProcess();
        using var host = new MacWorkspace(Path.Combine(_directory, "host.db"), new FakeProcess());
        using var client = new MacWorkspace(Path.Combine(_directory, "client.db"), process);
        await host.InitializeAsync(); await client.InitializeAsync();
        await host.PeerSync.RestoreAsync(); await client.PeerSync.RestoreAsync();
        var key = await host.PeerSync.ShareAsync(true);
        Assert.False(string.IsNullOrWhiteSpace(key));
        process.Result = new(0, key + "\n", "");
        var info = await host.PeerSync.GetInfoAsync();
        using (var http = new HttpClient(WinWork.Core.PeerSync.PeerCertificatePin.CreateHandler(info.Fingerprint)))
        {
            var json = await http.GetStringAsync($"https://127.0.0.1:{info.Port}/api/peer/hello");
            var hello = System.Text.Json.JsonSerializer.Deserialize<WinWork.Core.PeerSync.PeerHello>(json)!;
            Assert.True(hello.IsValid(), json);
            Assert.Equal(System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier, hello.Platform);
        }
        var peer = new WinWork.Core.PeerSync.DiscoveredPeer($"https://127.0.0.1:{info.Port}",
            new WinWork.Core.PeerSync.PeerHello(info.InstanceName, info.InstanceId, "test", "test", info.Fingerprint));
        await host.SaveQuickNoteAsync("host note");
        await client.SaveQuickNoteAsync("client note");
        await client.PeerSync.PairAsync(peer, key!, default);
        await client.PeerSync.SyncNowAsync();
        Assert.Equal("Up to date", client.PeerSync.Status);
        Assert.NotNull(client.PeerSync.LastSync);
        Assert.Contains(await host.ReadLibraryAsync(), l => l.Notes == "client note");
        Assert.Contains(await client.ReadLibraryAsync(), l => l.Notes == "host note");
        Assert.Contains(process.Calls, c => c.Arguments.Contains("add-generic-password"));
        Assert.Contains(process.Calls, c => c.Arguments.Contains("find-generic-password"));
        Assert.DoesNotContain(key!, await File.ReadAllTextAsync(Path.Combine(_directory, "client.db.peer.json")));
        await Assert.ThrowsAsync<InvalidOperationException>(() => client.PeerSync.ShareAsync(true));
        await client.PeerSync.UnpairAsync();
        Assert.Contains(process.Calls, c => c.Arguments.Contains("delete-generic-password"));
        Assert.Contains(await client.ReadLibraryAsync(), l => l.Notes == "host note");
        Assert.NotEqual(key, await host.ReadSettingAsync("PeerSync.ApiKeyHash"));
        await host.PeerSync.ShareAsync(false);
        Assert.False((await host.PeerSync.GetInfoAsync()).Running);
        await host.PeerSync.ShareAsync(true);
        host.PeerSync.Dispose();
        Assert.False((await host.PeerSync.GetInfoAsync()).Running);
        using var restored = new MacWorkspace(Path.Combine(_directory, "host.db"), new FakeProcess());
        await restored.InitializeAsync(); await restored.PeerSync.RestoreAsync();
        Assert.True((await restored.PeerSync.GetInfoAsync()).Running);
    }
    public void Dispose() { SqliteConnection.ClearAllPools(); Directory.Delete(_directory, true); }
}
