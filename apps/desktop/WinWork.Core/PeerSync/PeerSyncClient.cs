using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using WinWork.Core.Interfaces;
using WinWork.Core.Remote;
using WinWork.Core.Services;
using WinWork.Data;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.PeerSync;

/// <summary>How many items a person would recognise are in this library.</summary>
public sealed record PeerLibraryCounts(int Items, int Folders, int Tags, int Apps)
{
    public override string ToString() => $"{Items} item(s), {Folders} folder(s), {Tags} tag(s), {Apps} app(s)";
}

/// <summary>Result of testing one device: a plain message and, when WorkOps answered, the device.</summary>
public sealed record PeerConnectionTest(bool Ok, string Message, DiscoveredPeer? Peer = null);

/// <summary>
/// The paired device's side, shared by the Windows and Mac apps: test the connection, and sync when asked.
/// Works straight after pairing, without a restart, and never syncs on its own.
/// </summary>
public sealed class PeerSyncClient(IServiceScopeFactory scopes, IStorageConfiguration config, ISecretStorage secrets,
    PeerSyncManager manager, PeerDiscoveryService discovery)
{
    public const string LastSyncKey = "PeerSync.LastSyncUtc";
    public const string PeerNameKey = "PeerSync.PairedName";
    private readonly SemaphoreSlim _gate = new(1, 1);
    private string _status = "Not paired";
    private DateTime? _lastSync;
    public event Action? StatusChanged;
    /// <summary>Raised (on a background thread) after a sync, so open lists can reload.</summary>
    public event Action? DataChanged;
    public string Status { get => _status; set { _status = value; StatusChanged?.Invoke(); } }
    public DateTime? LastSync { get => _lastSync; private set { _lastSync = value; StatusChanged?.Invoke(); } }
    public string? PairedName { get; private set; }
    public bool IsPaired => config.UsePeerSync && config.PeerInstanceId != null;
    /// <summary>The data lives on a remote backend (Remote API), so LAN sync must stay out of the way.</summary>
    public bool UsesServer => !config.UsePeerSync && config.CurrentMode != StorageMode.LocalOnly;
    public string? PairedUrl => IsPaired ? config.ApiBaseUrl : null;

    /// <summary>Reads what earlier runs left: the paired device's name and the last sync.</summary>
    public async Task LoadAsync()
    {
        using var scope = scopes.CreateScope();
        var settings = scope.ServiceProvider.GetRequiredService<ISettingsService>();
        PairedName = IsPaired ? await settings.GetSettingAsync(PeerNameKey) : null;
        _lastSync = IsPaired && DateTime.TryParse(await settings.GetSettingAsync(LastSyncKey), null,
            System.Globalization.DateTimeStyles.RoundtripKind, out var last) ? last : null;
        Status = !IsPaired ? "Not paired" : _lastSync == null ? "Paired; press Sync now" : "Last sync went well";
    }

    private const string ReminderKey = "PeerSync.LastReminderUtc";

    /// <summary>"Last sync was 4 days ago…" when it is time to say so; remembers that it was said.</summary>
    public async Task<string?> TakeReminderAsync(DateTime nowUtc)
    {
        if (!IsPaired || LastSync is not { } last || nowUtc - last < LanSyncText.RemindAfter) return null;
        using var scope = scopes.CreateScope();
        DateTime? said = DateTime.TryParse(await scope.ServiceProvider.GetRequiredService<ISettingsService>().GetSettingAsync(ReminderKey), null,
            System.Globalization.DateTimeStyles.RoundtripKind, out var at) ? at : null;
        var text = LanSyncText.Reminder(PairedName, last, said, nowUtc);
        if (text != null) await SaveAsync(ReminderKey, nowUtc.ToString("O"));
        return text;
    }

    public async Task<PeerLibraryCounts> CountAsync()
    {
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
        var folders = await db.Links.CountAsync(l => l.Type == LinkType.Folder);
        return new(await db.Links.CountAsync() - folders, folders, await db.Tags.CountAsync(), await db.Apps.CountAsync());
    }

    public async Task<int> CountConflictsAsync()
    {
        using var scope = scopes.CreateScope();
        // Leftovers of an old server sync don't count: only a paired device's conflicts can be reviewed.
        return !IsPaired ? 0 : await scope.ServiceProvider.GetRequiredService<WinWorkDbContext>().SyncTrackingEntries
            .CountAsync(e => e.Status == SyncStatus.Conflicted);
    }

    /// <summary>Devices on this network, without this one.</summary>
    public async Task<IReadOnlyList<DiscoveredPeer>> FindAsync(CancellationToken ct = default)
    {
        var own = await manager.GetInfoAsync();
        var found = await discovery.FindAsync(own.Port, ct);
        return found.Where(p => own.InstanceId.Length == 0 || p.Hello.InstanceId != own.InstanceId).ToArray();
    }

    /// <summary>
    /// Is WorkOps reachable at this address, and, when it is the paired device, does it still accept this one?
    /// </summary>
    public async Task<PeerConnectionTest> TestAsync(string address, CancellationToken ct = default)
    {
        var own = await manager.GetInfoAsync();
        var check = await discovery.CheckAddressAsync(address, own.Port, ct);
        return await FinishTestAsync(check, own, ct);
    }

    internal async Task<PeerConnectionTest> FinishTestAsync(PeerAddressCheck check, PeerHostInfo own, CancellationToken ct)
    {
        if (check.Peer is not { } peer) return new(false, check.Message);
        var name = peer.Hello.InstanceName;
        if (own.InstanceId.Length > 0 && peer.Hello.InstanceId == own.InstanceId)
            return new(false, "That address is this device. Enter the other device's address.");
        if (!IsPaired || config.PeerInstanceId != peer.Hello.InstanceId)
            return new(true, $"Connection works. Found {name} ({Platform(peer.Hello.Platform)}). Next: pair with it.", peer);
        if (config.PeerFingerprint == null || PeerCertificatePin.Normalize(config.PeerFingerprint) != PeerCertificatePin.Normalize(peer.Hello.CertFingerprint))
            return new(false, $"{name} answered, but its security certificate changed since pairing. If you reset WorkOps there, unpair and pair again.", peer);
        try
        {
            var key = await secrets.RetrieveAsync(PeerSyncManager.CredentialKey(peer.Hello.InstanceId)) ?? "";
            await new PeerPairingClient().PairAsync(peer.BaseUrl, key, config.PeerFingerprint, ct);
            return new(true, $"Connection works. {name} is paired with this device and ready to sync.", peer);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
        catch (Exception ex) when (ex is ArgumentException || ex is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Unauthorized })
        { return new(false, $"{name} answered, but no longer knows this device. Unpair, then pair again.", peer); }
        catch (Exception ex) { return new(false, PeerPairingClient.Explain(ex, new Uri(peer.BaseUrl).Authority)); }
    }

    /// <summary>"Windows PC", "Mac" or the raw platform.</summary>
    public static string Platform(string rid) => rid.StartsWith("win", StringComparison.OrdinalIgnoreCase) ? "Windows PC"
        : rid.StartsWith("osx", StringComparison.OrdinalIgnoreCase) || rid.StartsWith("mac", StringComparison.OrdinalIgnoreCase) ? "Mac" : rid;

    /// <summary>Finishes pairing after the person confirmed that both screens show the same code.</summary>
    public async Task CompletePairingAsync(PeerJoinAttempt attempt, string apiKey, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            await manager.JoinAsync(attempt.Peer, apiKey, ct);
            PairedName = attempt.Peer.Hello.InstanceName;
            await SaveAsync(PeerNameKey, PairedName);
            await SaveAsync(LastSyncKey, "");
            LastSync = null;
            Status = "Paired; press Sync now";
        }
        finally { _gate.Release(); }
    }

    public async Task UnpairAsync()
    {
        await _gate.WaitAsync();
        try
        {
            await manager.UnpairAsync();
            PairedName = null; LastSync = null;
            Status = "Not paired; your items stay on both devices";
        }
        finally { _gate.Release(); }
    }

    /// <summary>One sync in both directions, only when someone asks for it.</summary>
    public async Task<SyncResult> SyncNowAsync()
    {
        await _gate.WaitAsync();
        try
        {
            if (!IsPaired) throw new InvalidOperationException("Pair with a device first.");
            Status = "Syncing…";
            var result = await RunAsync();
            if (!result.Success && result.ErrorCount == 0 && !result.LockedByOtherClient)
            {
                // Say what is wrong in plain words. A router may also have given the other device a new address.
                var test = await TestAsync(config.ApiBaseUrl!);
                if (!test.Ok && test.Peer == null && await FindMovedPeerAsync()) result = await RunAsync();
                else if (!test.Ok) result.Error = test.Message;
            }
            if (result.Success) result.ConflictCount = await CountConflictsAsync(); // Sending and receiving can meet the same one.
            if (result.Success)
            {
                LastSync = DateTime.UtcNow;
                await SaveAsync(LastSyncKey, LastSync.Value.ToString("O"));
            }
            Status = Describe(result);
            DataChanged?.Invoke();
            return result;
        }
        catch (Exception ex)
        {
            PeerSyncLog.Error("sync", "Sync now", ex);
            Status = "Sync failed: " + ex.Message;
            return new() { Success = false, Error = ex.Message };
        }
        finally { _gate.Release(); }
    }

    private async Task<SyncResult> RunAsync()
    {
        using var http = Http();
        using var scope = scopes.CreateScope();
        return await Service(http, scope).SyncAsync();
    }

    /// <summary>File sharing lost the paired device: looks for it at a new address, without touching the sync status.</summary>
    internal async Task<bool> FollowMovedPeerAsync()
    {
        await _gate.WaitAsync();
        try { return IsPaired && await FindMovedPeerAsync(quiet: true); }
        finally { _gate.Release(); }
    }

    private async Task<bool> FindMovedPeerAsync(bool quiet = false)
    {
        if (!quiet) Status = "Looking for " + (PairedName ?? "the paired device") + "…";
        var moved = (await FindAsync()).FirstOrDefault(p => p.Hello.InstanceId == config.PeerInstanceId &&
            PeerCertificatePin.Normalize(p.Hello.CertFingerprint) == PeerCertificatePin.Normalize(config.PeerFingerprint!) &&
            p.BaseUrl.TrimEnd('/') != config.ApiBaseUrl?.TrimEnd('/'));
        if (moved == null) return false;
        PeerSyncLog.Write("sync", $"The paired device moved from {config.ApiBaseUrl} to {moved.BaseUrl}.");
        await config.SetPeerConfigAsync(moved.BaseUrl, config.PeerFingerprint!, config.PeerInstanceId!);
        return true;
    }

    public static string Describe(SyncResult result)
    {
        var moved = result.PushedCount + result.PulledCount == 0 ? "nothing new to copy"
            : $"sent {result.PushedCount}, received {result.PulledCount}";
        if (result.LockedByOtherClient) return "Another device is syncing right now. Try again in a minute.";
        if (result.ErrorCount > 0) return $"Sync finished with problems: {moved}; {result.ErrorCount} item(s) could not be copied: {result.Errors.FirstOrDefault()}";
        if (!result.Success) return "Sync failed: " + (result.Error ?? "unknown error");
        return result.ConflictCount > 0 ? $"{result.ConflictCount} conflict(s) to review; {moved}" : "Up to date: " + moved;
    }

    /// <summary>Runs an action with a sync service for the paired device, for reviewing conflicts.</summary>
    public async Task<T> WithServiceAsync<T>(Func<ISyncService, Task<T>> action)
    {
        await _gate.WaitAsync();
        try
        {
            if (!IsPaired) throw new InvalidOperationException("Pair with a device first.");
            using var http = Http();
            using var scope = scopes.CreateScope();
            return await action(Service(http, scope));
        }
        finally { _gate.Release(); }
    }

    /// <summary>Waits for a running sync or pairing to finish, for a clean exit.</summary>
    public async Task WhenIdleAsync() { await _gate.WaitAsync(); _gate.Release(); }

    private HttpClient Http() => new(PeerCertificatePin.CreateHandler(config.PeerFingerprint ?? "")) { Timeout = TimeSpan.FromSeconds(100) };

    private SyncService Service(HttpClient http, IServiceScope scope)
    {
        var api = new WinWorkApiClient(http, NullLogger<WinWorkApiClient>.Instance);
        api.SetBaseUrl(config.ApiBaseUrl!);
        api.SetApiKeyProvider(() => secrets.RetrieveAsync(PeerSyncManager.CredentialKey(config.PeerInstanceId!)));
        return new SyncService(api, config, new SyncTrackingRepository(scope.ServiceProvider.GetRequiredService<WinWorkDbContext>()),
            NullLogger<SyncService>.Instance, scopes);
    }

    private async Task SaveAsync(string key, string value)
    {
        using var scope = scopes.CreateScope();
        await scope.ServiceProvider.GetRequiredService<ISettingsService>().SetSettingAsync(key, value);
    }
}
