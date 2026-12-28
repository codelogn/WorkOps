namespace WinWork.Core.Interfaces;

/// <summary>
/// Storage mode configuration — determines whether data operations go to local SQLite, remote API, or both.
/// </summary>
public interface IStorageConfiguration
{
    bool UsePeerSync => false;
    string? PeerFingerprint => null;
    string? PeerInstanceId => null;
    Task SetPeerConfigAsync(string baseUrl, string fingerprint, string instanceId) => throw new NotSupportedException();
    /// <summary>Forgets the paired LAN device and goes back to this device's own library.</summary>
    Task ClearPeerConfigAsync() => throw new NotSupportedException();
    StorageMode CurrentMode { get; }
    string? ApiBaseUrl { get; }
    string? ApiUsername { get; }
    string? ApiPassword { get; }
    string? ClientId { get; }
    bool AutoSyncEnabled { get; }
    int AutoSyncIntervalSeconds { get; }
    
    /// <summary>Whether the current mode uses local SQLite at all.</summary>
    bool UsesLocalStorage => CurrentMode is StorageMode.LocalOnly or StorageMode.LocalWithSync;
    
    /// <summary>Whether the current mode communicates with the remote API.</summary>
    bool UsesRemoteApi => CurrentMode is StorageMode.RemoteOnly or StorageMode.LocalWithSync;
    
    /// <summary>Whether sync is relevant (only in LocalWithSync mode).</summary>
    bool IsSyncMode => CurrentMode == StorageMode.LocalWithSync;
    
    Task SetModeAsync(StorageMode mode);
    Task SetApiConfigAsync(string baseUrl, string username, string password);
    Task SetAutoSyncAsync(bool enabled, int intervalSeconds = 300);
}

/// <summary>
/// Determines how data is stored and whether sync is active.
/// </summary>
public enum StorageMode
{
    /// <summary>Pure offline — all data in local SQLite. No API connection.</summary>
    LocalOnly = 0,
    
    /// <summary>Pure remote — all CRUD goes directly to the remote API. No local SQLite data tables.</summary>
    RemoteOnly = 1,
    
    /// <summary>
    /// Hybrid — data saved to local SQLite first, then synced bidirectionally with the API.
    /// Supports offline work, conflict detection, and smart merge.
    /// </summary>
    LocalWithSync = 2,
}
