using System.Text.Json;
using WinWork.Core.Interfaces;
using WinWork.Core.Remote;

namespace WorkOps.Mac.Sync;

/// <summary>LAN-only configuration beside this workspace, never Windows/cloud credentials.</summary>
public sealed class MacPeerConfiguration(string path) : IStorageConfiguration
{
    private StorageConfigData _data = new();
    public bool UsePeerSync => _data.UsePeerSync;
    public string? PeerFingerprint => _data.PeerFingerprint;
    public string? PeerInstanceId => _data.PeerInstanceId;
    public StorageMode CurrentMode => UsePeerSync ? StorageMode.LocalWithSync : StorageMode.LocalOnly;
    public string? ApiBaseUrl => _data.ApiBaseUrl;
    public string? ApiUsername => null;
    public string? ApiPassword => null;
    public string? ClientId => _data.ClientId;
    public bool AutoSyncEnabled => false; // LAN sync runs only when someone presses Sync now.
    public int AutoSyncIntervalSeconds => 30;
    public async Task LoadAsync()
    {
        if (File.Exists(path)) _data = JsonSerializer.Deserialize<StorageConfigData>(await File.ReadAllTextAsync(path))
            ?? throw new IOException("LAN configuration is invalid.");
    }
    private async Task SaveAsync(StorageConfigData next)
    {
        var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            await File.WriteAllTextAsync(temp, JsonSerializer.Serialize(next));
            File.Move(temp, path, overwrite: true);
            _data = next;
        }
        finally { if (File.Exists(temp)) File.Delete(temp); }
    }
    public Task SetPeerConfigAsync(string baseUrl, string fingerprint, string instanceId) => SaveAsync(new()
    {
        UsePeerSync = true, Mode = StorageMode.LocalWithSync, ApiBaseUrl = baseUrl,
        PeerFingerprint = fingerprint, PeerInstanceId = instanceId,
        ClientId = _data.ClientId ?? Guid.NewGuid().ToString("N")
    });
    public Task SetModeAsync(StorageMode mode)
    {
        if (mode != StorageMode.LocalOnly) throw new NotSupportedException("Pair through LAN settings.");
        return ClearPeerConfigAsync();
    }
    public Task ClearPeerConfigAsync() => SaveAsync(new() { ClientId = _data.ClientId });
    public Task SetApiConfigAsync(string url, string user, string password) => throw new NotSupportedException();
    public Task SetAutoSyncAsync(bool enabled, int intervalSeconds = 300) => throw new NotSupportedException();
}
