using WinWork.Core.Interfaces;
using WinWork.Core.PeerSync;
using WinWork.Core.Remote;

namespace WorkOps.Mac.Sync;

/// <summary>
/// LAN sync for one Mac workspace: sharing, pairing and syncing when asked. The work is done by the same
/// <see cref="PeerSyncManager"/> and <see cref="PeerSyncClient"/> the Windows app uses.
/// </summary>
public sealed class MacPeerSync : IDisposable
{
    private readonly MacPeerConfiguration _config;
    private int _disposed;
    public PeerSyncManager Manager { get; }
    public PeerSyncClient Client { get; }

    public MacPeerSync(MacPeerConfiguration config, PeerSyncManager manager, PeerSyncClient client)
    {
        _config = config; Manager = manager; Client = client;
        client.StatusChanged += () => StatusChanged?.Invoke();
        client.DataChanged += () => DataChanged?.Invoke();
        manager.ChangesReceived += () => DataChanged?.Invoke();
    }

    /// <summary>Raised (on a background thread) whenever <see cref="Status"/> or <see cref="LastSync"/> changes.</summary>
    public event Action? StatusChanged;
    /// <summary>Raised (on a background thread) after a sync here, or when a paired device sent changes.</summary>
    public event Action? DataChanged;
    public string Status => Client.Status;
    public DateTime? LastSync => Client.LastSync;
    public bool IsPaired => Client.IsPaired;

    public Task<PeerHostInfo> GetInfoAsync() => Manager.GetInfoAsync();
    public LanSyncModel CreateModel() => new(Manager, Client);

    public Task RestoreAsync() => Task.Run(async () =>
    {
        await _config.LoadAsync();
        await Client.LoadAsync();
        await Manager.RestoreAsync();
    });

    /// <summary>LAN sync troubleshooting mode: records discovery, pairing and sync steps (never keys) to a small log.</summary>
    public Task SetTroubleshootingAsync(bool enabled) => Task.Run(() => Manager.SetTroubleshootingAsync(enabled));
    /// <summary>Host side: let paired devices copy this device's saved server passwords (off by default).</summary>
    public Task<bool> GetSharePasswordsAsync() => Task.Run(Manager.GetShareServerPasswordsAsync);
    public Task SetSharePasswordsAsync(bool enabled) => Task.Run(() => Manager.SetShareServerPasswordsAsync(enabled));

    /// <summary>
    /// Copies the host's saved server passwords into the Mac Keychain. Syncs first, so items that arrived
    /// with this pairing are known and their passwords can be matched.
    /// </summary>
    public Task<PeerCredentialImportResult> CopyPasswordsAsync(CancellationToken ct = default) => Task.Run(async () =>
    {
        await Client.SyncNowAsync();
        return await Manager.ImportCredentialsAsync(ct);
    }, ct);

    public Task UnpairAsync() => Task.Run(Client.UnpairAsync);
    public Task SyncNowAsync() => Task.Run(Client.SyncNowAsync);

    public Task<List<SyncConflict>> ReadConflictsAsync() => Task.Run(() =>
        Client.WithServiceAsync(service => service.GetPendingConflictsAsync()));

    public Task ResolveConflictAsync(SyncConflict conflict, ConflictResolution resolution) => Task.Run(async () =>
    {
        if (resolution is not (ConflictResolution.KeepServer or ConflictResolution.KeepClient))
            throw new ArgumentException("Choose the host or local version.");
        await Client.WithServiceAsync(async service => { await service.ResolveConflictAsync(conflict, resolution); return true; });
        Client.Status = "Conflict resolved; press Sync now to send your kept changes";
        DataChanged?.Invoke();
    });

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        // Off the UI thread, so an Avalonia continuation is never blocked while the app exits.
        Task.Run(async () => { await Client.WhenIdleAsync().ConfigureAwait(false); await Manager.StopAsync().ConfigureAwait(false); })
            .GetAwaiter().GetResult();
    }
}
