using Microsoft.EntityFrameworkCore;
using WinWork.Data;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography.X509Certificates;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Core.Services;

namespace WinWork.Core.PeerSync;

public sealed record PeerHostInfo(bool Enabled, bool Running, int Port, string InstanceName, string InstanceId, string Fingerprint, string? Error);

/// <summary>UI-agnostic settings/pairing lifecycle shared with future Mac UI.</summary>
public sealed class PeerSyncManager(IServiceScopeFactory scopes, IStorageConfiguration config, ISecretStorage secrets, PeerSyncHost host) : IDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private X509Certificate2? _certificate;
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
                await host.StopAsync(); await Save(settings.SetSettingAsync("PeerSync.Enabled", false)); return await GetInfoAsync();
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
            var key = PeerApiKey.Generate(); var hash = PeerApiKey.Hash(key);
            await Save(settings.SetSettingAsync("PeerSync.ApiKeyHash", hash)); host.UpdateKeyHash(hash);
            return key; // Only returned once; neither host plaintext key nor client keys enter SQLite.
        }
        finally { _gate.Release(); }
    }
    public async Task RestoreAsync()
    {
        var info = await GetInfoAsync();
        if (info.Enabled && config.CurrentMode == StorageMode.LocalOnly) await SetEnabledAsync(true, info.Port, info.InstanceName);
        else await host.StopAsync();
    }
    public async Task PairAsync(string baseUrl, string apiKey, CancellationToken ct = default, string? expectedFingerprint = null)
    {
        await _gate.WaitAsync(ct);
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
            if (pairing.Count > 0 && (string)pairing[0][0] != hello.InstanceId)
                throw new InvalidOperationException("This database has sync history for another host. Choose a separate/backed-up database before pairing a different source of truth.");
            if (pairing.Count == 0 && (!config.UsePeerSync || config.PeerInstanceId != hello.InstanceId) && await db.SyncTrackingEntries.AnyAsync(e => e.ServerId > 0, ct))
                throw new InvalidOperationException("This database already has remote sync identity mappings. Use a separate/backed-up database for the LAN host to avoid overwriting unrelated IDs.");
            await secrets.StoreAsync(CredentialKey(hello.InstanceId), apiKey);
            await PeerSql.Execute(db, "INSERT OR IGNORE INTO PeerSyncPairing VALUES(1,$p0)", hello.InstanceId);
            await config.SetPeerConfigAsync(baseUrl, hello.CertFingerprint, hello.InstanceId);
        }
        finally { _gate.Release(); }
    }
    public Task StopAsync() => host.StopAsync();
    public void Dispose() { Task.Run(StopAsync).GetAwaiter().GetResult(); _certificate?.Dispose(); }
}
