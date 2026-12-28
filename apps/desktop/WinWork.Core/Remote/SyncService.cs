using System.Reflection;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;
using WinWork.Data;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Remote;

/// <summary>
/// Syncs this library with a remote server (apps/web) or with a paired device on the network, for the UI and the timer.
///
///   Push: take the other side's lock, send the changed items, note the answers, release the lock.
///   Pull: fetch everything newer than last time and apply it.
///   Sync: push, then pull.
///
/// How items are matched, versioned and merged is in <see cref="PeerSync.PeerReplication"/>, for both kinds of partner.
/// An item changed on two devices becomes a conflict, kept in its SyncTrackingEntry until somebody chooses.
/// </summary>
public class SyncService : ISyncService
{
    private readonly IRemoteApiClient _api;
    private readonly IStorageConfiguration _config;
    private readonly ISyncTrackingRepository _tracking;
    private readonly ILogger<SyncService> _logger;
    private readonly IServiceScopeFactory? _scopeFactory;
    private System.Timers.Timer? _autoSyncTimer;
    private readonly SemaphoreSlim _syncLock = new(1, 1);

    public bool IsSyncing { get; private set; }
    public DateTime? LastSyncTime { get; private set; }

    public event EventHandler<SyncResultEventArgs>? SyncCompleted;
    public event EventHandler<SyncConflictEventArgs>? ConflictDetected;

    public SyncService(
        IRemoteApiClient api,
        IStorageConfiguration config,
        ISyncTrackingRepository tracking,
        ILogger<SyncService> logger,
        IServiceScopeFactory? scopeFactory = null)
    {
        _api = api;
        _config = config;
        _tracking = tracking;
        _logger = logger;
        _scopeFactory = scopeFactory;
    }

    private PeerSync.PeerReplication Peer => new(_api, _config, _scopeFactory ?? throw new InvalidOperationException("Peer sync requires a database scope factory."));
    private async Task<SyncResult> RunAsync(string name, Func<Task<SyncResult>> work)
    {
        if (!await _syncLock.WaitAsync(TimeSpan.FromSeconds(5)))
            return new SyncResult { Success = false, Error = "Sync already in progress locally" };
        try
        {
            IsSyncing = true;
            var result = await work();
            var line = $"{name} to {_config.ApiBaseUrl}: " +
                (result.Success ? "ok" : "failed") + $", {result.PushedCount} sent, {result.PulledCount} received, {result.ConflictCount} conflict(s)" +
                (result.Error == null ? "." : $". {result.Error}");
            PeerSync.PeerSyncLog.Write("sync", line); SyncLog(line);
            if (result.Success) LastSyncTime = DateTime.UtcNow;
            foreach (var conflict in result.Conflicts) OnConflictDetected(conflict);
            OnSyncCompleted(result);
            return result;
        }
        catch (Exception ex)
        {
            PeerSync.PeerSyncLog.Error("sync", $"{name} to {_config.ApiBaseUrl}", ex); SyncLog($"{name} failed: {ex.Message}");
            _logger.LogError(ex, "{Name} failed", name);
            var result = new SyncResult { Success = false, Error = ex.Message }; OnSyncCompleted(result); return result;
        }
        finally { IsSyncing = false; _syncLock.Release(); }
    }

    public Task<SyncResult> PushChangesAsync() => RunAsync("Push", () => Peer.PushAsync());
    public Task<SyncResult> PullChangesAsync() => RunAsync("Pull", () => Peer.PullAsync());

    /// <summary>Appends a line to the log that Settings, Sync &amp; Conflicts shows. That page is about the remote server.</summary>
    private void SyncLog(string message)
    {
        if (_config.UsePeerSync) return;
        try
        {
            var logPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "WinWork", "sync_pull_debug.log");
            Directory.CreateDirectory(Path.GetDirectoryName(logPath)!);
            File.AppendAllText(logPath, $"[{DateTime.UtcNow:O}] {message}{Environment.NewLine}");
        }
        catch { /* best-effort logging */ }
    }

    // ─── Full Sync ──────────────────────────────────────────────────

    public async Task<SyncResult> SyncAsync()
    {
        _logger.LogInformation("Starting full bidirectional sync...");

        var pushResult = await PushChangesAsync();
        // Continue with pull even if push fails due to lock — we can still pull. With a paired device, a few
        // items it refused must not stop everything else from arriving either.
        // While another PC syncs with the server, this one waits: a pull now could take unsent edits for conflicts.
        if (!pushResult.Success && !(_config.UsePeerSync && pushResult.LockedByOtherClient) && pushResult.ErrorCount == 0)
            return pushResult;

        var pullResult = await PullChangesAsync();
        // The pull finds what the push found, with the newest version of it.
        var conflicts = pullResult.Conflicts.Concat(pushResult.Conflicts).DistinctBy(c => (c.EntityType, c.LocalId)).ToList();

        return new SyncResult
        {
            Success = pullResult.Success && pushResult.ErrorCount == 0,
            PushedCount = pushResult.PushedCount,
            PulledCount = pullResult.PulledCount,
            ConflictCount = conflicts.Count,
            ErrorCount = pushResult.ErrorCount + pullResult.ErrorCount,
            Conflicts = conflicts,
            Errors = pushResult.Errors.Concat(pullResult.Errors).ToList(),
            LockedByOtherClient = pushResult.LockedByOtherClient,
            LockHeldBy = pushResult.LockHeldBy,
        };
    }

    // ─── Full Upload (initial local → server migration) ─────────────

    public Task<SyncResult> FullUploadAsync() => _config.UsePeerSync ? PushChangesAsync() : RunAsync("Upload", async () =>
    {
        var readAt = DateTime.UtcNow;
        var entities = await GatherLocalEntitiesAsync();
        return entities.Count == 0 ? new SyncResult { Success = true } : await Peer.UploadAllAsync(entities, readAt);
    });

    /// <summary>
    /// Gathers all local SQLite entities into a dictionary keyed by entity type name (snake_case).
    /// Each value is a list of dictionaries representing entity data with snake_case keys.
    /// </summary>
    private async Task<Dictionary<string, List<Dictionary<string, object?>>>> GatherLocalEntitiesAsync()
    {
        if (_scopeFactory == null)
        {
            _logger.LogWarning("No IServiceScopeFactory available — cannot gather local data for full upload.");
            return new();
        }

        using var scope = _scopeFactory.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();

        var entities = new Dictionary<string, List<Dictionary<string, object?>>>();

        // Query each entity type (order doesn't matter here — server processes in dependency order)
        // Wrap each in try/catch so a missing table doesn't crash the entire upload
        async Task<List<Dictionary<string, object?>>> SafeQuery<T>(string key, Func<Task<List<T>>> query) where T : class
        {
            try
            {
                return (await query()).Select(EntityToDict).ToList();
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Skipping entity type '{Key}' — table may not exist yet", key);
                return new();
            }
        }

        entities["tag"] = await SafeQuery("tag", () => db.Tags.AsNoTracking().ToListAsync());
        entities["link"] = await SafeQuery("link", () => db.Links.AsNoTracking().ToListAsync());
        entities["link_tag"] = await SafeQuery("link_tag", () => db.LinkTags.AsNoTracking().ToListAsync());
        entities["app_settings"] = await SafeQuery("app_settings", () => db.AppSettings.AsNoTracking().Where(e => !e.Key.StartsWith("PeerSync.")).ToListAsync()); // LAN sync's are for this PC only.
        entities["notification"] = await SafeQuery("notification", () => db.Notifications.AsNoTracking().ToListAsync());
        entities["hot_nav"] = await SafeQuery("hot_nav", () => db.HotNavs.AsNoTracking().ToListAsync());
        entities["hot_nav_root"] = await SafeQuery("hot_nav_root", () => db.HotNavRoots.AsNoTracking().ToListAsync());
        entities["app"] = await SafeQuery("app", () => db.Apps.AsNoTracking().ToListAsync());
        entities["app_version"] = await SafeQuery("app_version", () => db.AppVersions.AsNoTracking().ToListAsync());
        entities["app_execution_log"] = await SafeQuery("app_execution_log", () => db.AppExecutionLogs.AsNoTracking().ToListAsync());
        entities["app_step"] = await SafeQuery("app_step", () => db.AppSteps.AsNoTracking().ToListAsync());
        entities["step_connection"] = await SafeQuery("step_connection", () => db.StepConnections.AsNoTracking().ToListAsync());
        entities["app_trigger"] = await SafeQuery("app_trigger", () => db.AppTriggers.AsNoTracking().ToListAsync());
        entities["component_type"] = await SafeQuery("component_type", () => db.ComponentTypes.AsNoTracking().ToListAsync());
        entities["component_instance"] = await SafeQuery("component_instance", () => db.ComponentInstances.AsNoTracking().ToListAsync());
        entities["instance_version"] = await SafeQuery("instance_version", () => db.InstanceVersions.AsNoTracking().ToListAsync());
        entities["app_setting"] = await SafeQuery("app_setting", () => db.AppSpecificSettings.AsNoTracking().ToListAsync());

        // Remove empty collections to keep payload lean
        foreach (var key in entities.Keys.Where(k => entities[k].Count == 0).ToList())
            entities.Remove(key);

        return entities;
    }

    /// <summary>
    /// Converts an entity object to a flat dictionary with snake_case keys,
    /// excluding navigation properties and converting enums to integers.
    /// </summary>
    private static Dictionary<string, object?> EntityToDict(object entity)
    {
        var dict = new Dictionary<string, object?>();
        var properties = entity.GetType().GetProperties(BindingFlags.Public | BindingFlags.Instance);

        foreach (var prop in properties)
        {
            var type = prop.PropertyType;
            var underlyingType = Nullable.GetUnderlyingType(type) ?? type;

            // Skip navigation properties: collections (except string)
            if (type != typeof(string) && typeof(System.Collections.IEnumerable).IsAssignableFrom(type))
                continue;

            // Skip navigation properties: entity references from WinWork.Models
            // but NOT enums (e.g. LinkType) which should be serialized as integers
            if (underlyingType.Namespace == "WinWork.Models" && !underlyingType.IsEnum)
                continue;

            // Skip computed/[NotMapped] properties that have no setter
            if (prop.GetSetMethod() == null)
                continue;

            var value = prop.GetValue(entity);

            // Convert enums to their integer value (Flask DB stores ints)
            if (underlyingType.IsEnum && value != null)
                value = Convert.ToInt32(value);

            dict[ToSnakeCase(prop.Name)] = value;
        }

        return dict;
    }

    /// <summary>Converts PascalCase to snake_case.</summary>
    private static string ToSnakeCase(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;

        var sb = new StringBuilder();
        for (int i = 0; i < input.Length; i++)
        {
            var c = input[i];
            if (char.IsUpper(c))
            {
                if (i > 0) sb.Append('_');
                sb.Append(char.ToLowerInvariant(c));
            }
            else
            {
                sb.Append(c);
            }
        }
        return sb.ToString();
    }

    // ─── Full Download (initial server → local import) ──────────────

    public async Task<SyncResult> FullDownloadAsync()
    {
        if (_config.UsePeerSync) return await PullChangesAsync();
        if (!await _syncLock.WaitAsync(TimeSpan.FromSeconds(5)))
            return new SyncResult { Success = false, Error = "Sync already in progress" };

        try
        {
            IsSyncing = true;
            _logger.LogInformation("Starting full download (server → local)...");

            var resp = await _api.GetJsonAsync("api/sync/full-export");

            if (!resp.Success)
                return new SyncResult { Success = false, Error = resp.Error };

            var result = new SyncResult { Success = true };
            LastSyncTime = DateTime.UtcNow;
            OnSyncCompleted(result);
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Full download failed");
            return new SyncResult { Success = false, Error = ex.Message };
        }
        finally
        {
            IsSyncing = false;
            _syncLock.Release();
        }
    }

    // ─── Conflict Resolution ────────────────────────────────────────

    public async Task ResolveConflictAsync(SyncConflict conflict, ConflictResolution resolution, object? mergedData = null)
    {
        await _syncLock.WaitAsync();
        try { await Peer.ResolveAsync(conflict, resolution, mergedData); }
        finally { _syncLock.Release(); }
    }

    // ─── Sync Status ────────────────────────────────────────────────

    public async Task<SyncStatusSummary> GetSyncStatusAsync()
    {
        var summaryData = await _tracking.GetSummaryAsync();
        var summary = new SyncStatusSummary();

        foreach (var (entityType, statusCounts) in summaryData)
        {
            var entityStatus = new EntitySyncStatus { EntityType = entityType };

            foreach (var (status, count) in statusCounts)
            {
                entityStatus.Total += count;
                switch (status)
                {
                    case SyncStatus.Synced:
                    case SyncStatus.PulledFromServer:
                        entityStatus.Synced += count;
                        break;
                    case SyncStatus.PendingPush:
                    case SyncStatus.NewLocal:
                        entityStatus.PendingPush += count;
                        break;
                    case SyncStatus.Conflicted:
                        entityStatus.Conflicted += count;
                        break;
                }
            }

            summary.TotalTracked += entityStatus.Total;
            summary.Synced += entityStatus.Synced;
            summary.PendingPush += entityStatus.PendingPush;
            summary.Conflicted += entityStatus.Conflicted;
            summary.ByEntityType[entityType] = entityStatus;
        }

        return summary;
    }

    public async Task<List<SyncConflict>> GetPendingConflictsAsync()
    {
        if (_scopeFactory == null) return (await _tracking.GetConflictedEntriesAsync()).Select(PeerSync.PeerReplication.Conflict).ToList();
        using var scope = _scopeFactory.CreateScope();
        var entries = await scope.ServiceProvider.GetRequiredService<WinWorkDbContext>().SyncTrackingEntries.AsNoTracking().Where(e => e.Status == SyncStatus.Conflicted).ToListAsync();
        return entries.Select(PeerSync.PeerReplication.Conflict).ToList();
    }

    // ─── Mark Dirty ─────────────────────────────────────────────────

    public async Task MarkDirtyAsync(string entityType, int localId, string action = "update")
    {
        await _tracking.MarkDirtyAsync(entityType, localId, action);
        await _tracking.SaveChangesAsync();
    }

    // ─── Auto-Sync Timer ────────────────────────────────────────────

    public void StartAutoSync(int intervalSeconds = 300)
    {
        StopAutoSync();
        var interval = Math.Max(30, intervalSeconds) * 1000;
        _autoSyncTimer = new System.Timers.Timer(interval);
        _autoSyncTimer.Elapsed += async (_, _) =>
        {
            try { await SyncAsync(); }
            catch (Exception ex) { _logger.LogError(ex, "Auto-sync failed"); }
        };
        _autoSyncTimer.AutoReset = true;
        _autoSyncTimer.Start();
        _logger.LogInformation("Auto-sync started with {Interval}s interval", intervalSeconds);
    }

    public void StopAutoSync()
    {
        _autoSyncTimer?.Stop();
        _autoSyncTimer?.Dispose();
        _autoSyncTimer = null;
        _logger.LogInformation("Auto-sync stopped");
    }

    // ─── Events ─────────────────────────────────────────────────────

    private void OnSyncCompleted(SyncResult result)
    {
        SyncCompleted?.Invoke(this, new SyncResultEventArgs(result));
    }

    private void OnConflictDetected(SyncConflict conflict)
    {
        ConflictDetected?.Invoke(this, new SyncConflictEventArgs(conflict));
    }
}
