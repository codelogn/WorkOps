using Microsoft.EntityFrameworkCore;
using WinWork.Data;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;

namespace WinWork.Core.PeerSync;

/// <summary>A device this one allowed to sync. Only a hash of its key is kept.</summary>
public sealed record PeerDevice(string Id, string Name, string Platform, string KeyHash, DateTime PairedAtUtc, DateTime? LastSyncUtc = null);

public sealed record PeerHostInfo(bool Enabled, bool Running, int Port, string InstanceName, string InstanceId, string Fingerprint, string? Error);

/// <summary>UI-agnostic settings/pairing lifecycle shared with future Mac UI.</summary>
public sealed class PeerSyncManager(IServiceScopeFactory scopes, IStorageConfiguration config, ISecretStorage secrets, PeerSyncHost host) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private X509Certificate2? _certificate;
    private readonly bool _wired = Wire(host, scopes, secrets);
    public static string CredentialKey(string instanceId) => "WinWork:PeerSync:" + instanceId;
    private ISettingsService Settings(IServiceScope scope) => scope.ServiceProvider.GetRequiredService<ISettingsService>();

    private static async Task Save(Task<bool> saved)
    {
        if (!await saved) throw new IOException("LAN settings could not be saved. Sharing has not been enabled.");
    }

    public async Task<PeerHostInfo> GetInfoAsync()
    {
        using var scope = scopes.CreateScope(); var settings = Settings(scope);
        var enabled = await settings.GetSettingAsync<bool>("PeerSync.Enabled");
        var port = await settings.GetSettingAsync<int>("PeerSync.Port");
        var name = await settings.GetSettingAsync("PeerSync.InstanceName");
        var id = await settings.GetSettingAsync("PeerSync.InstanceId");
        return new(enabled ?? false, host.IsRunning, port ?? 47820, string.IsNullOrWhiteSpace(name) ? Environment.MachineName : name, id ?? "",
            _certificate == null ? "" : PeerCertificatePin.GetFingerprint(_certificate), host.LastError);
    }
    public async Task<PeerHostInfo> SetEnabledAsync(bool enabled, int port, string instanceName)
    {
        if (port is < 1024 or > 65535) throw new ArgumentOutOfRangeException(nameof(port), "Choose a port from 1024 to 65535.");
        if (string.IsNullOrWhiteSpace(instanceName) || instanceName.Trim().Length > 80) throw new ArgumentException("Instance name must be 1 to 80 characters.");
        await _gate.WaitAsync();
        try
        {
            using var scope = scopes.CreateScope(); var settings = Settings(scope);
            if (!enabled)
            {
                // Close the listener even if settings persistence subsequently fails.
                await host.StopAsync(); await Save(settings.SetSettingAsync("PeerSync.Enabled", false));
                await Save(settings.SetSettingAsync("PeerSync.Port", port)); await Save(settings.SetSettingAsync("PeerSync.InstanceName", instanceName.Trim()));
                return await GetInfoAsync();
            }
            if (config.CurrentMode != StorageMode.LocalOnly) throw new InvalidOperationException("A LAN host must use Local Only storage. Do not share a database that is already syncing to another source of truth.");
            var id = await settings.GetSettingAsync("PeerSync.InstanceId");
            if (string.IsNullOrWhiteSpace(id)) { id = Guid.NewGuid().ToString("N"); await Save(settings.SetSettingAsync("PeerSync.InstanceId", id)); }
            var hash = await settings.GetSettingAsync("PeerSync.ApiKeyHash");
            if (string.IsNullOrWhiteSpace(hash)) { hash = PeerApiKey.Hash(PeerApiKey.Generate()); await Save(settings.SetSettingAsync("PeerSync.ApiKeyHash", hash)); }
            _certificate ??= new PeerCertificateStore(PeerLocalPaths.GetDefaultDirectory()).LoadOrCreate();
            // Darwin's OSDescription includes the full kernel build and exceeds the
            // public hello's 64-character platform bound. Advertise a compact OS/arch ID.
            var hello = new PeerHello(instanceName.Trim(), id!, Assembly.GetEntryAssembly()?.GetName().Version?.ToString() ?? "unknown", RuntimeInformation.RuntimeIdentifier, PeerCertificatePin.GetFingerprint(_certificate));
            host.UpdateDeviceKeys((await ReadDevicesAsync(settings)).Select(d => d.KeyHash));
            host.DeviceSynced -= NoteSync; host.DeviceSynced += NoteSync;
            await host.StartAsync(port, hash!, hello, _certificate);
            await Save(settings.SetSettingAsync("PeerSync.Port", port));
            await Save(settings.SetSettingAsync("PeerSync.InstanceName", instanceName.Trim()));
            await Save(settings.SetSettingAsync("PeerSync.Enabled", true));
            return await GetInfoAsync();
        }
        catch
        {
            await host.StopAsync(); throw;
        }
        finally { _gate.Release(); }
    }
    public async Task<string> RegenerateApiKeyAsync()
    {
        await _gate.WaitAsync();
        try
        {
            using var scope = scopes.CreateScope(); var settings = Settings(scope);
            var key = PeerApiKey.Generate(); var hash = PeerApiKey.Hash(key); PeerSyncLog.AddSecret(key);
            await Save(settings.SetSettingAsync("PeerSync.ApiKeyHash", hash)); host.UpdateKeyHash(hash);
            return key; // Only returned once; neither host plaintext key nor client keys enter SQLite.
        }
        finally { _gate.Release(); }
    }
    public async Task RestoreAsync()
    {
        await LoadTroubleshootingAsync();
        var info = await GetInfoAsync();
        if (info.Enabled && config.CurrentMode == StorageMode.LocalOnly) await SetEnabledAsync(true, info.Port, info.InstanceName);
        else await host.StopAsync();
    }
    public async Task PairAsync(string baseUrl, string apiKey, CancellationToken ct = default, string? expectedFingerprint = null)
    {
        await _gate.WaitAsync(ct);
        PeerSyncLog.Write("pair", $"Pairing with {baseUrl} started.");
        try
        {
            if ((await GetInfoAsync()).Enabled || host.IsRunning) throw new InvalidOperationException("Disable Share on local network before pairing this instance with another host.");
            // Never let discovery replace a saved trust pin. A changed certificate is an error,
            // even if the unauthenticated hello advertises that changed fingerprint.
            var saved = config.UsePeerSync ? config.PeerFingerprint : null;
            if (saved != null && expectedFingerprint != null && PeerCertificatePin.Normalize(saved) != PeerCertificatePin.Normalize(expectedFingerprint))
                throw new InvalidOperationException("The saved host certificate changed. Do not send your API key. Verify the host identity and explicitly remove the old pairing before pairing again.");
            var hello = await new PeerPairingClient().PairAsync(baseUrl, apiKey, saved ?? expectedFingerprint, ct);
            if (config.UsePeerSync && config.PeerInstanceId == hello.InstanceId && config.PeerFingerprint != null && PeerCertificatePin.Normalize(config.PeerFingerprint) != PeerCertificatePin.Normalize(hello.CertFingerprint))
                throw new InvalidOperationException("The paired instance certificate changed; pairing refused.");
            // Existing integer IDs/cursors belong to the previous host. Never reuse them for a
            // different host; that would silently overwrite unrelated data. Explicitly reset
            // on a backed-up database before changing source of truth.
            if (config.UsePeerSync && config.PeerInstanceId != null && config.PeerInstanceId != hello.InstanceId)
                throw new InvalidOperationException("This database is paired to another instance. Use a separate/backed-up local database for a different host.");
            using var dbScope = scopes.CreateScope();
            var db = dbScope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
            await PeerSyncSchema.EnsureAsync(db, ct);
            var pairing = await PeerSql.Query(db, "SELECT InstanceId FROM PeerSyncPairing WHERE Id=1");
            if (!config.UsePeerSync && config.CurrentMode != StorageMode.LocalOnly)
                throw new InvalidOperationException("This device uses a server for its data. Switch to Local Only first.");
            // Ids from an earlier sync partner (an old server, another device) mean nothing here. After a backup they
            // are dropped and every item counts as new, so the two libraries merge. Items are never deleted.
            await PeerFirstSync.BackupAsync(db);
            var known = pairing.Count > 0 && (string)pairing[0][0] == hello.InstanceId;
            await PeerFirstSync.MarkItemsToSendAsync(db, startOver: !known);
            await secrets.StoreAsync(CredentialKey(hello.InstanceId), apiKey);
            await PeerSql.Execute(db, "INSERT OR IGNORE INTO PeerSyncPairing VALUES(1,$p0)", hello.InstanceId);
            await config.SetPeerConfigAsync(baseUrl, hello.CertFingerprint, hello.InstanceId);
            PeerSyncLog.Write("pair", $"Paired with {hello.InstanceName} at {baseUrl}. Settings saved.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            PeerSyncLog.Error("pair", "Pairing", ex);
            throw;
        }
        finally { _gate.Release(); }
    }
    public Task StopAsync() => host.StopAsync();

    // ---- Pairing by code ------------------------------------------------------------------------------

    private const string DevicesKey = "PeerSync.Devices";
    /// <summary>Requests from other devices, for the question on this device's screen.</summary>
    public PeerPairingDesk Pairing => host.Pairing;
    /// <summary>Raised (on a server thread) after a paired device sent changes to this one.</summary>
    public event Action? ChangesReceived { add => host.ChangesReceived += value; remove => host.ChangesReceived -= value; }

    private static async Task<List<PeerDevice>> ReadDevicesAsync(ISettingsService settings)
    {
        var json = await settings.GetSettingAsync(DevicesKey);
        if (string.IsNullOrWhiteSpace(json)) return [];
        try { return System.Text.Json.JsonSerializer.Deserialize<List<PeerDevice>>(json) ?? []; }
        catch (System.Text.Json.JsonException) { return []; } // Unreadable: nobody is trusted until paired again.
    }

    /// <summary>Raised (on a server thread) after a device's last sync was noted.</summary>
    public event Action? DevicesChanged;
    private void NoteSync(string keyHash) => _ = Task.Run(() => NoteSyncAsync(keyHash));

    private async Task NoteSyncAsync(string keyHash)
    {
        try
        {
            await _gate.WaitAsync();
            try
            {
                using var scope = scopes.CreateScope(); var settings = Settings(scope);
                var devices = await ReadDevicesAsync(settings); var now = DateTime.UtcNow;
                var at = devices.FindIndex(d => d.KeyHash == keyHash);
                // One sync can fetch several times: note it once.
                if (at < 0 || now - devices[at].LastSyncUtc < TimeSpan.FromSeconds(5)) return;
                devices[at] = devices[at] with { LastSyncUtc = now };
                await SaveDevicesAsync(settings, devices);
            }
            finally { _gate.Release(); }
            DevicesChanged?.Invoke();
        }
        catch (Exception ex) { PeerSyncLog.Error("sync", "Noting a device's last sync", ex); } // Informational only.
    }

    /// <summary>Devices that may sync with this one.</summary>
    public async Task<IReadOnlyList<PeerDevice>> GetDevicesAsync()
    {
        using var scope = scopes.CreateScope();
        return await ReadDevicesAsync(Settings(scope));
    }

    private async Task SaveDevicesAsync(ISettingsService settings, List<PeerDevice> devices)
    {
        await Save(settings.SetSettingAsync(DevicesKey, System.Text.Json.JsonSerializer.Serialize(devices)));
        host.UpdateDeviceKeys(devices.Select(d => d.KeyHash));
    }

    /// <summary>The person pressed Allow: back up this library, then give the device its own key.</summary>
    public async Task<bool> AllowAsync(PeerPairingRequest request)
    {
        await _gate.WaitAsync();
        try
        {
            using var scope = scopes.CreateScope(); var settings = Settings(scope);
            await PeerFirstSync.BackupAsync(scope.ServiceProvider.GetRequiredService<WinWorkDbContext>());
            var key = PeerApiKey.Generate(); PeerSyncLog.AddSecret(key);
            var devices = await ReadDevicesAsync(settings);
            var next = devices.Where(d => d.Id != request.DeviceId)
                .Append(new(request.DeviceId, request.DeviceName, request.Platform, PeerApiKey.Hash(key), DateTime.UtcNow)).ToList();
            await SaveDevicesAsync(settings, next); // Known before the device can use the key.
            if (host.Pairing.Approve(request.Id, key)) { PeerSyncLog.Write("pair", $"Allowed {request.DeviceName} ({request.Address})."); return true; }
            await SaveDevicesAsync(settings, devices); // It gave up in the meantime.
            return false;
        }
        finally { _gate.Release(); }
    }

    public bool Refuse(PeerPairingRequest request)
    {
        PeerSyncLog.Write("pair", $"Refused {request.DeviceName} ({request.Address}).");
        return host.Pairing.Deny(request.Id);
    }

    /// <summary>The device's key stops working at once. Items stay on both devices.</summary>
    public async Task RemoveDeviceAsync(string deviceId)
    {
        await _gate.WaitAsync();
        try
        {
            using var scope = scopes.CreateScope(); var settings = Settings(scope);
            await SaveDevicesAsync(settings, (await ReadDevicesAsync(settings)).Where(d => d.Id != deviceId).ToList());
        }
        finally { _gate.Release(); }
    }

    /// <summary>Asks another device to pair. Both screens then show <see cref="PeerJoinAttempt.Code"/>.</summary>
    public async Task<PeerJoinAttempt> AskToPairAsync(DiscoveredPeer peer, CancellationToken ct = default)
    {
        if (config.UsePeerSync) throw new PeerPairingStoppedException("This device is already paired. Unpair it first.");
        if (config.CurrentMode != StorageMode.LocalOnly) throw new PeerPairingStoppedException("This device uses a server for its data. Switch to Local Only under Remote API, restart WorkOps, then pair.");
        using var scope = scopes.CreateScope(); var settings = Settings(scope);
        var id = await settings.GetSettingAsync("PeerSync.InstanceId");
        if (string.IsNullOrWhiteSpace(id)) { id = Guid.NewGuid().ToString("N"); await Save(settings.SetSettingAsync("PeerSync.InstanceId", id)); }
        var name = (await GetInfoAsync()).InstanceName;
        return await PeerJoinAttempt.StartAsync(peer, id!, name.Length > 80 ? name[..80] : name, RuntimeInformation.RuntimeIdentifier, ct);
    }

    /// <summary>
    /// Saves the pairing on the joining device. One device shares and the others join it, so this one stops
    /// sharing by itself. If anything fails, sharing is turned back on and nothing is paired.
    /// </summary>
    internal async Task JoinAsync(DiscoveredPeer peer, string apiKey, CancellationToken ct)
    {
        var before = await GetInfoAsync();
        if (before.Enabled || before.Running) await SetEnabledAsync(false, before.Port, before.InstanceName);
        try { await PairAsync(peer.BaseUrl, apiKey, ct, peer.Hello.CertFingerprint); }
        catch
        {
            if (before.Enabled) try { await SetEnabledAsync(true, before.Port, before.InstanceName); } catch (Exception ex) { PeerSyncLog.Error("pair", "Turning sharing back on", ex); }
            throw;
        }
    }

    public async Task UnpairAsync()
    {
        await _gate.WaitAsync();
        try
        {
            var id = config.PeerInstanceId;
            await config.ClearPeerConfigAsync();
            if (id != null) await secrets.DeleteAsync(CredentialKey(id));
        }
        finally { _gate.Release(); }
    }

    /// <summary>Whether LAN sync troubleshooting mode is on (off by default). Applies it to this run.</summary>
    public async Task<bool> LoadTroubleshootingAsync()
    {
        using var scope = scopes.CreateScope();
        var on = await Settings(scope).GetSettingAsync<bool>(PeerSyncLog.SettingKey) ?? false;
        if (on == PeerSyncLog.Enabled) return on;
        PeerSyncLog.Configure(on, PeerSyncLog.DefaultFilePath());
        if (on) PeerSyncLog.Write("log", $"Storage mode {config.CurrentMode}" + (config.UsePeerSync ? $", paired to {config.ApiBaseUrl}." : ", not paired."));
        return on;
    }

    public async Task SetTroubleshootingAsync(bool enabled)
    {
        using var scope = scopes.CreateScope();
        if (!await Settings(scope).SetSettingAsync(PeerSyncLog.SettingKey, enabled))
            throw new IOException("The troubleshooting setting could not be saved.");
        if (!enabled) PeerSyncLog.Write("log", "Troubleshooting mode off.");
        PeerSyncLog.Configure(enabled, PeerSyncLog.DefaultFilePath());
        if (enabled)
        {
            var info = await GetInfoAsync();
            PeerSyncLog.Write("log", $"Sharing {(info.Enabled ? "on" : "off")}, host {(info.Running ? "running" : "stopped")} on port {info.Port}" +
                (info.Error == null ? "" : $", last error: {info.Error}") + $". Storage mode {config.CurrentMode}" +
                (config.UsePeerSync ? $", paired to {config.ApiBaseUrl}." : ", not paired."));
            PeerSyncLog.Write("log", "This device: " + PeerDiscoveryService.DescribeAddresses() + ".");
        }
    }

    private static bool Wire(PeerSyncHost host, IServiceScopeFactory scopes, ISecretStorage secrets)
    {
        host.CredentialExport = apiKey => ExportCredentialsAsync(scopes, secrets, apiKey);
        return true;
    }

    /// <summary>Host side: whether paired devices may copy saved server passwords (off by default).</summary>
    public async Task<bool> GetShareServerPasswordsAsync()
    {
        using var scope = scopes.CreateScope();
        return await Settings(scope).GetSettingAsync<bool>(PeerCredentialShare.SettingKey) ?? false;
    }
    public async Task SetShareServerPasswordsAsync(bool enabled)
    {
        using var scope = scopes.CreateScope();
        if (!await Settings(scope).SetSettingAsync(PeerCredentialShare.SettingKey, enabled))
            throw new IOException("The password sharing setting could not be saved.");
    }

    internal static async Task<string?> ExportCredentialsAsync(IServiceScopeFactory scopes, ISecretStorage secrets, string apiKey)
    {
        using var scope = scopes.CreateScope();
        var settings = scope.ServiceProvider.GetRequiredService<ISettingsService>();
        if (await settings.GetSettingAsync<bool>(PeerCredentialShare.SettingKey) != true) return null;
        var links = await scope.ServiceProvider.GetRequiredService<WinWorkDbContext>().Links.AsNoTracking()
            .Where(l => l.Type == WinWork.Models.LinkType.Server || l.Type == WinWork.Models.LinkType.Terminals).ToListAsync();
        var found = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var key in PeerCredentialShare.CollectKeys(links).Take(PeerCredentialShare.MaxEntries))
            if (await secrets.RetrieveAsync(key) is { Length: > 0 } secret) found[key] = secret;
        return PeerCredentialShare.Seal(found, apiKey);
    }

    /// <summary>
    /// Client side: copies the host's saved server passwords into this device's secret store (Keychain on a Mac),
    /// over the pinned connection. Only keys that this device's own synced items reference are stored.
    /// </summary>
    public async Task<PeerCredentialImportResult> ImportCredentialsAsync(CancellationToken ct = default)
    {
        if (!config.UsePeerSync || config.ApiBaseUrl == null || config.PeerInstanceId == null || config.PeerFingerprint == null)
            throw new InvalidOperationException("Pair with a device first.");
        var apiKey = await secrets.RetrieveAsync(CredentialKey(config.PeerInstanceId))
            ?? throw new InvalidOperationException("The pairing key is missing. Pair again.");
        using var http = new HttpClient(PeerCertificatePin.CreateHandler(config.PeerFingerprint)) { Timeout = TimeSpan.FromSeconds(30) };
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(PeerCertificatePin.ValidateBaseUrl(config.ApiBaseUrl), PeerCredentialShare.Route.TrimStart('/')));
        request.Headers.Add("X-WorkOps-Api-Key", apiKey);
        using var response = await http.SendAsync(request, ct);
        if (response.StatusCode == System.Net.HttpStatusCode.Forbidden)
            throw new InvalidOperationException("The other device doesn't share saved passwords yet. Turn on \"Let paired devices copy saved server passwords\" in its LAN sync settings, then try again.");
        response.EnsureSuccessStatusCode();
        var body = await response.Content.ReadAsStringAsync(ct);
        if (body.Length > 4 * 1024 * 1024) throw new InvalidDataException("The password payload is too large.");
        var received = PeerCredentialShare.Open(body, apiKey);
        using var scope = scopes.CreateScope();
        var links = await scope.ServiceProvider.GetRequiredService<WinWorkDbContext>().Links.AsNoTracking()
            .Where(l => l.Type == WinWork.Models.LinkType.Server || l.Type == WinWork.Models.LinkType.Terminals).ToListAsync(ct);
        var (store, missing) = PeerCredentialShare.Select(received, PeerCredentialShare.CollectKeys(links));
        foreach (var (key, secret) in store) await secrets.StoreAsync(key, secret);
        return new(store.Count, missing);
    }
    public void Dispose() { Task.Run(StopAsync).GetAwaiter().GetResult(); _certificate?.Dispose(); }
}
