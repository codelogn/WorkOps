using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WinWork.Core.Interfaces;
using WinWork.Data.Repositories;
using WinWork.Core.PeerSync;
using WinWork.Core.Remote;

namespace WorkOps.Mac.Sync;

/// <summary>Owns opt-in host, pinned client and bounded background sync for one workspace.</summary>
public sealed class MacPeerSync(IServiceScopeFactory scopes, MacPeerConfiguration config,
    ISecretStorage secrets, PeerSyncManager manager, PeerDiscoveryService discovery) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly CancellationTokenSource _stop = new();
    private Task? _loop;
    private int _disposed;
    private string _status = "Not paired";
    private DateTime? _lastSync;
    /// <summary>Raised (on a background thread) whenever <see cref="Status"/> or <see cref="LastSync"/> changes.</summary>
    public event Action? StatusChanged;
    public string Status { get => _status; private set { _status = value; StatusChanged?.Invoke(); } }
    public DateTime? LastSync { get => _lastSync; private set { _lastSync = value; StatusChanged?.Invoke(); } }
    public bool IsPaired => config.UsePeerSync;
    public string? PairedUrl => config.ApiBaseUrl;
    public event Action? DataChanged;
    public Task<PeerHostInfo> GetInfoAsync() => manager.GetInfoAsync();
    public Task<IReadOnlyList<DiscoveredPeer>> FindAsync(CancellationToken ct) => discovery.FindAsync(cancellationToken: ct);
    /// <summary>Checks one typed address when Find devices doesn't list the other device.</summary>
    public Task<PeerAddressCheck> CheckAddressAsync(string address, CancellationToken ct) =>
        Task.Run(() => discovery.CheckAddressAsync(address, cancellationToken: ct), ct);
    public Task RestoreAsync() => Task.Run(() => RestoreCoreAsync());
    /// <summary>LAN sync troubleshooting mode: records discovery, pairing and sync steps (never keys) to a small log.</summary>
    public Task SetTroubleshootingAsync(bool enabled) => Task.Run(() => manager.SetTroubleshootingAsync(enabled));
    private async Task RestoreCoreAsync()
    {
        await config.LoadAsync();
        await manager.RestoreAsync();
        Status = IsPaired ? "Paired; waiting for sync" : "Not paired";
        _loop = Task.Run(LoopAsync);
    }
    private async Task LoopAsync()
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        try
        {
            while (await timer.WaitForNextTickAsync(_stop.Token).ConfigureAwait(false))
                if (IsPaired) await SyncNowAsync().ConfigureAwait(false);
                else if ((await manager.GetInfoAsync().ConfigureAwait(false)).Running) DataChanged?.Invoke();
        }
        catch (OperationCanceledException) when (_stop.IsCancellationRequested) { }
    }
    public Task<string?> ShareAsync(bool enabled) => Task.Run(() => ShareCoreAsync(enabled));
    private async Task<string?> ShareCoreAsync(bool enabled)
    {
        await _gate.WaitAsync();
        try
        {
            var info = await manager.GetInfoAsync();
            var key = enabled && !info.Enabled ? await manager.RegenerateApiKeyAsync() : null;
            await manager.SetEnabledAsync(enabled, info.Port, info.InstanceName);
            return key;
        }
        finally { _gate.Release(); }
    }
    public Task<string> RegenerateAsync() => Task.Run(manager.RegenerateApiKeyAsync);
    public Task PairAsync(DiscoveredPeer peer, string key, CancellationToken ct) => Task.Run(() => PairCoreAsync(peer, key, ct));
    private async Task PairCoreAsync(DiscoveredPeer peer, string key, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await manager.PairAsync(peer.BaseUrl, key, ct, peer.Hello.CertFingerprint);
            Status = "Paired; sync now or wait for automatic sync";
        }
        finally { _gate.Release(); }
    }
    /// <summary>Host side: let paired devices copy this device's saved server passwords (off by default).</summary>
    public Task<bool> GetSharePasswordsAsync() => Task.Run(manager.GetShareServerPasswordsAsync);
    public Task SetSharePasswordsAsync(bool enabled) => Task.Run(() => manager.SetShareServerPasswordsAsync(enabled));
    /// <summary>
    /// Copies the host's saved server passwords into the Mac Keychain. Syncs first, so items that arrived
    /// with this pairing are known and their passwords can be matched.
    /// </summary>
    public async Task<PeerCredentialImportResult> CopyPasswordsAsync(CancellationToken ct = default)
    {
        await SyncNowAsync();
        return await Task.Run(async () =>
        {
            await _gate.WaitAsync(ct);
            try { return await manager.ImportCredentialsAsync(ct); }
            finally { _gate.Release(); }
        }, ct);
    }
    public Task UnpairAsync() => Task.Run(() => UnpairCoreAsync());
    private async Task UnpairCoreAsync()
    {
        await _gate.WaitAsync();
        try
        {
            var id = config.PeerInstanceId;
            await config.SetModeAsync(StorageMode.LocalOnly);
            if (id != null) await secrets.DeleteAsync(PeerSyncManager.CredentialKey(id));
            Status = "Not paired; local data and sync history retained";
        }
        finally { _gate.Release(); }
    }
    public Task SyncNowAsync() => Task.Run(() => SyncNowCoreAsync());
    private async Task SyncNowCoreAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (!IsPaired) throw new InvalidOperationException("Pair with a device first.");
            using var http = new HttpClient(PeerCertificatePin.CreateHandler(config.PeerFingerprint ?? ""))
                { Timeout = TimeSpan.FromSeconds(30) };
            var api = new WinWorkApiClient(http, NullLogger<WinWorkApiClient>.Instance);
            api.SetBaseUrl(config.ApiBaseUrl!);
            api.SetApiKeyProvider(() => secrets.RetrieveAsync(PeerSyncManager.CredentialKey(config.PeerInstanceId!)));
            using var scope = scopes.CreateScope();
            var service = new SyncService(api, config, scope.ServiceProvider.GetRequiredService<ISyncTrackingRepository>(),
                NullLogger<SyncService>.Instance, scopes);
            var result = await service.SyncAsync();
            Status = result.ConflictCount > 0 ? $"{result.ConflictCount} conflict(s) pending; local and remote versions retained" :
                result.LockedByOtherClient ? "Host busy; will retry automatically" :
                result.Success && result.ErrorCount == 0 ? "Up to date" :
                result.Error ?? string.Join("; ", result.Errors.DefaultIfEmpty("Sync failed"));
            if (result.Success) LastSync = DateTime.UtcNow;
            DataChanged?.Invoke();
        }
        catch (Exception ex) { Status = "Sync failed: " + ex.Message; }
        finally { _gate.Release(); }
    }
    // The outer gate serializes resolution with automatic/manual sync and pairing.
    private async Task<T> WithSyncService<T>(Func<SyncService, Task<T>> action)
    {
        await _gate.WaitAsync();
        try
        {
            if (!IsPaired) throw new InvalidOperationException("Pair with a device first.");
            using var http = new HttpClient(PeerCertificatePin.CreateHandler(config.PeerFingerprint ?? ""))
                { Timeout = TimeSpan.FromSeconds(30) };
            var api = new WinWorkApiClient(http, NullLogger<WinWorkApiClient>.Instance);
            api.SetBaseUrl(config.ApiBaseUrl!);
            api.SetApiKeyProvider(() => secrets.RetrieveAsync(PeerSyncManager.CredentialKey(config.PeerInstanceId!)));
            using var scope = scopes.CreateScope();
            var service = new SyncService(api, config, scope.ServiceProvider.GetRequiredService<ISyncTrackingRepository>(),
                NullLogger<SyncService>.Instance, scopes);
            return await action(service);
        }
        finally { _gate.Release(); }
    }
    public Task<List<SyncConflict>> ReadConflictsAsync() => Task.Run(() =>
        WithSyncService(service => service.GetPendingConflictsAsync()));
    public Task ResolveConflictAsync(SyncConflict conflict, ConflictResolution resolution) => Task.Run(async () =>
    {
        if (resolution is not (ConflictResolution.KeepServer or ConflictResolution.KeepClient))
            throw new ArgumentException("Choose the host or local version.");
        await WithSyncService(async service =>
        {
            await service.ResolveConflictAsync(conflict, resolution);
            Status = "Conflict resolved; sync to send any retained local changes";
            return true;
        });
        DataChanged?.Invoke();
    });

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
        _stop.Cancel();
        // Do not block an Avalonia continuation while the app exits.
        Task.Run(async () => { if (_loop != null) await _loop.ConfigureAwait(false);
            await _gate.WaitAsync().ConfigureAwait(false);
            try { await manager.StopAsync().ConfigureAwait(false); }
            finally { _gate.Release(); }
        }).GetAwaiter().GetResult();
        _stop.Dispose();
    }
}
