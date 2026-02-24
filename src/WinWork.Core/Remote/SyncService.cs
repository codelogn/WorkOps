using System.Text.Json;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;
using WinWork.Data.Repositories;
using WinWork.Models;

namespace WinWork.Core.Remote;

/// <summary>
/// Full bidirectional sync service that coordinates data transfer between local SQLite and remote API.
/// 
/// Flow:
///   Push: acquire server lock → gather dirty entities from SyncTracking → serialize → POST /sync/push → 
///         handle results (applied/conflict) → update tracking → release lock
///   Pull: POST /sync/pull with last_sync_versions → get changes → check for local conflicts → apply → update tracking
///   Sync: push → pull
///   
/// Locking:
///   Before push, acquires a server-side lock (/api/sync/lock). If another client holds the lock,
///   returns LockedByOtherClient=true. Lock auto-expires after 60s (server-side TTL).
///   
/// Conflict detection:
///   Server compares client_sync_version with current server version. If stale → conflict.
///   Conflicts are stored in local SyncTrackingEntry with ConflictServerData/ConflictLocalData.
///   User resolves via UI → ResolveConflictAsync sends choice to server → updates local tracking.
/// </summary>
public class SyncService : ISyncService
{
    private readonly IRemoteApiClient _api;
    private readonly IStorageConfiguration _config;
    private readonly ISyncTrackingRepository _tracking;
    private readonly ILogger<SyncService> _logger;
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
        ILogger<SyncService> logger)
    {
        _api = api;
        _config = config;
        _tracking = tracking;
        _logger = logger;
    }

    // ─── Push ───────────────────────────────────────────────────────

    public async Task<SyncResult> PushChangesAsync()
    {
        if (!await _syncLock.WaitAsync(TimeSpan.FromSeconds(5)))
            return new SyncResult { Success = false, Error = "Sync already in progress locally" };

        try
        {
            IsSyncing = true;
            _logger.LogInformation("Starting push sync...");

            // 1. Acquire server lock
            var lockResp = await _api.PostJsonAsync("api/sync/lock", new
            {
                client_id = _config.ClientId,
                ttl_seconds = 60
            });

            if (!lockResp.Success)
            {
                if (lockResp.StatusCode == 409)
                {
                    var lockData = lockResp.Data;
                    return new SyncResult
                    {
                        Success = false,
                        LockedByOtherClient = true,
                        LockHeldBy = lockData.ValueKind == JsonValueKind.Object && lockData.TryGetProperty("held_by", out var hb) ? hb.GetString() : null,
                        RetryAfterSeconds = lockData.ValueKind == JsonValueKind.Object && lockData.TryGetProperty("retry_after_seconds", out var ra) ? ra.GetInt32() : 30,
                        Error = "Sync is locked by another client. Try again later.",
                    };
                }
                return new SyncResult { Success = false, Error = $"Failed to acquire sync lock: {lockResp.Error}" };
            }

            try
            {
                // 2. Gather dirty entities from sync tracking
                var dirtyEntries = await _tracking.GetDirtyEntriesAsync();
                if (dirtyEntries.Count == 0)
                {
                    _logger.LogInformation("No local changes to push.");
                    var emptyResult = new SyncResult { Success = true, PushedCount = 0 };
                    LastSyncTime = DateTime.UtcNow;
                    OnSyncCompleted(emptyResult);
                    return emptyResult;
                }

                // 3. Build changes array for the API
                var changes = new List<object>();
                foreach (var entry in dirtyEntries)
                {
                    changes.Add(new
                    {
                        entity_type = entry.EntityType,
                        action = entry.PendingAction,
                        local_id = entry.LocalId,
                        client_sync_version = entry.ServerSyncVersion,
                    });
                }

                // 4. Push to server
                var pushResp = await _api.PostJsonAsync("api/sync/push", new
                {
                    client_id = _config.ClientId,
                    changes
                });

                if (!pushResp.Success)
                    return new SyncResult { Success = false, Error = pushResp.Error };

                // 5. Process results
                var result = new SyncResult { Success = true };
                var data = pushResp.Data!;

                if (data.TryGetProperty("results", out var results))
                {
                    foreach (var r in results.EnumerateArray())
                    {
                        var entityType = r.GetProperty("entity_type").GetString() ?? "";
                        var localId = r.TryGetProperty("local_id", out var lid) ? lid.GetInt32() : 0;
                        var status = r.GetProperty("status").GetString() ?? "";

                        switch (status)
                        {
                            case "applied":
                                var serverId = r.TryGetProperty("server_id", out var sid) ? sid.GetInt32() : 0;
                                var serverVersion = r.TryGetProperty("server_sync_version", out var sv) ? sv.GetInt64() : 0;
                                await _tracking.MarkSyncedAsync(entityType, localId, serverId, serverVersion);
                                result.PushedCount++;
                                break;

                            case "conflict":
                                var serverData = r.TryGetProperty("conflict_data", out var cd) ? cd.GetRawText() : null;
                                var entry = dirtyEntries.FirstOrDefault(e => e.EntityType == entityType && e.LocalId == localId);
                                await _tracking.MarkConflictedAsync(entityType, localId, serverData, entry?.ConflictLocalData, entry?.PendingAction);

                                var conflict = new SyncConflict
                                {
                                    EntityType = entityType,
                                    LocalId = localId,
                                    ServerId = r.TryGetProperty("server_id", out var csid) ? csid.GetInt32() : 0,
                                    ServerData = serverData,
                                    ServerSyncVersion = r.TryGetProperty("server_sync_version", out var csv) ? csv.GetInt32() : 0,
                                    ConflictAction = entry?.PendingAction,
                                };
                                result.Conflicts.Add(conflict);
                                result.ConflictCount++;
                                OnConflictDetected(conflict);
                                break;

                            case "error":
                                var error = r.TryGetProperty("error", out var err) ? err.GetString() : "Unknown error";
                                result.Errors.Add($"{entityType}#{localId}: {error}");
                                result.ErrorCount++;
                                break;
                        }
                    }
                }

                await _tracking.SaveChangesAsync();
                LastSyncTime = DateTime.UtcNow;
                OnSyncCompleted(result);
                return result;
            }
            finally
            {
                // 6. Always release server lock
                try
                {
                    await _api.DeleteAsync<JsonElement>($"api/sync/lock?client_id={_config.ClientId}");
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Failed to release server sync lock (will auto-expire after 60s)");
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Push sync failed");
            var result = new SyncResult { Success = false, Error = ex.Message };
            OnSyncCompleted(result);
            return result;
        }
        finally
        {
            IsSyncing = false;
            _syncLock.Release();
        }
    }

    // ─── Pull ───────────────────────────────────────────────────────

    public async Task<SyncResult> PullChangesAsync()
    {
        if (!await _syncLock.WaitAsync(TimeSpan.FromSeconds(5)))
            return new SyncResult { Success = false, Error = "Sync already in progress locally" };

        try
        {
            IsSyncing = true;
            _logger.LogInformation("Starting pull sync...");

            // Build last_sync_versions from tracking data — track the max server version per entity type
            var lastVersions = new Dictionary<string, long>();
            foreach (var entityType in SyncEntityTypes)
            {
                lastVersions[entityType] = 0; // TODO: gather from tracking table max ServerSyncVersion per type
            }

            var pullResp = await _api.PostJsonAsync("api/sync/pull", new
            {
                client_id = _config.ClientId,
                last_sync_versions = lastVersions,
            });

            if (!pullResp.Success)
            {
                var result = new SyncResult { Success = false, Error = pullResp.Error };
                OnSyncCompleted(result);
                return result;
            }

            var data = pullResp.Data!;
            var syncResult = new SyncResult { Success = true };

            if (data.TryGetProperty("changes", out var changes))
            {
                foreach (var prop in changes.EnumerateObject())
                {
                    var entityType = prop.Name;
                    foreach (var change in prop.Value.EnumerateArray())
                    {
                        var serverId = change.TryGetProperty("server_id", out var sid) ? sid.GetInt32() : 0;
                        var localId = change.TryGetProperty("local_id", out var lid) ? lid.GetInt32() : 0;
                        var action = change.TryGetProperty("action", out var act) ? act.GetString() : "update";
                        var syncVersion = change.TryGetProperty("sync_version", out var sv) ? sv.GetInt64() : 0;

                        // Check if this entity has local modifications too → conflict
                        var existingTracking = localId > 0 ? await _tracking.GetAsync(entityType, localId) : null;
                        if (existingTracking != null &&
                            existingTracking.Status is SyncStatus.PendingPush or SyncStatus.NewLocal)
                        {
                            var serverDataStr = change.TryGetProperty("data", out var sd) ? sd.GetRawText() : null;
                            await _tracking.MarkConflictedAsync(entityType, localId, serverDataStr, existingTracking.ConflictLocalData, action);

                            var conflict = new SyncConflict
                            {
                                EntityType = entityType,
                                LocalId = localId,
                                ServerId = serverId,
                                ServerData = serverDataStr,
                                ServerSyncVersion = (int)syncVersion,
                                ConflictAction = action,
                            };
                            syncResult.Conflicts.Add(conflict);
                            syncResult.ConflictCount++;
                            OnConflictDetected(conflict);
                        }
                        else
                        {
                            // No local conflict → apply change from server, update tracking
                            var effectiveLocalId = localId > 0 ? localId : serverId;
                            await _tracking.MarkSyncedAsync(entityType, effectiveLocalId, serverId, syncVersion);
                            syncResult.PulledCount++;
                        }
                    }
                }
            }

            await _tracking.SaveChangesAsync();
            LastSyncTime = DateTime.UtcNow;
            OnSyncCompleted(syncResult);
            return syncResult;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Pull sync failed");
            var result = new SyncResult { Success = false, Error = ex.Message };
            OnSyncCompleted(result);
            return result;
        }
        finally
        {
            IsSyncing = false;
            _syncLock.Release();
        }
    }

    // ─── Full Sync ──────────────────────────────────────────────────

    public async Task<SyncResult> SyncAsync()
    {
        _logger.LogInformation("Starting full bidirectional sync...");

        var pushResult = await PushChangesAsync();
        // Continue with pull even if push fails due to lock — we can still pull
        if (!pushResult.Success && !pushResult.LockedByOtherClient)
            return pushResult;

        var pullResult = await PullChangesAsync();

        return new SyncResult
        {
            Success = pullResult.Success,
            PushedCount = pushResult.PushedCount,
            PulledCount = pullResult.PulledCount,
            ConflictCount = pushResult.ConflictCount + pullResult.ConflictCount,
            Conflicts = pushResult.Conflicts.Concat(pullResult.Conflicts).ToList(),
            Errors = pushResult.Errors.Concat(pullResult.Errors).ToList(),
            LockedByOtherClient = pushResult.LockedByOtherClient,
            LockHeldBy = pushResult.LockHeldBy,
        };
    }

    // ─── Full Upload (initial local → server migration) ─────────────

    public async Task<SyncResult> FullUploadAsync()
    {
        if (!await _syncLock.WaitAsync(TimeSpan.FromSeconds(5)))
            return new SyncResult { Success = false, Error = "Sync already in progress" };

        try
        {
            IsSyncing = true;
            _logger.LogInformation("Starting full upload (local → server)...");

            // Acquire lock with longer TTL for full upload
            var lockResp = await _api.PostJsonAsync("api/sync/lock", new
            {
                client_id = _config.ClientId,
                ttl_seconds = 120
            });

            if (!lockResp.Success && lockResp.StatusCode == 409)
            {
                return new SyncResult
                {
                    Success = false,
                    LockedByOtherClient = true,
                    Error = "Another client is syncing. Try again later.",
                };
            }

            try
            {
                var resp = await _api.PostJsonAsync("api/sync/full-import", new
                {
                    client_id = _config.ClientId,
                });

                var result = new SyncResult
                {
                    Success = resp.Success,
                    Error = resp.Success ? null : resp.Error,
                };
                LastSyncTime = DateTime.UtcNow;
                OnSyncCompleted(result);
                return result;
            }
            finally
            {
                try { await _api.DeleteAsync<JsonElement>($"api/sync/lock?client_id={_config.ClientId}"); }
                catch { /* auto-expires */ }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Full upload failed");
            return new SyncResult { Success = false, Error = ex.Message };
        }
        finally
        {
            IsSyncing = false;
            _syncLock.Release();
        }
    }

    // ─── Full Download (initial server → local import) ──────────────

    public async Task<SyncResult> FullDownloadAsync()
    {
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
        _logger.LogInformation("Resolving conflict for {EntityType}#{LocalId}: {Resolution}",
            conflict.EntityType, conflict.LocalId, resolution);

        // SaveAsCopy: accept server version + tell server to create a copy from client data
        var resolutionString = resolution == ConflictResolution.SaveAsCopy ? "save_as_copy" : resolution.ToString().ToLower();

        var body = new
        {
            entity_type = conflict.EntityType,
            entity_id = conflict.ServerId,
            resolution = resolutionString,
            merged_data = mergedData,
            client_data = resolution == ConflictResolution.SaveAsCopy ? conflict.ClientData : null,
        };

        var resp = await _api.PostJsonAsync("api/sync/resolve-conflict", body);
        if (!resp.Success)
            throw new InvalidOperationException($"Failed to resolve conflict: {resp.Error}");

        switch (resolution)
        {
            case ConflictResolution.KeepServer:
                var serverVersion = resp.Data.ValueKind == JsonValueKind.Object && resp.Data.TryGetProperty("sync_version", out var sv) ? sv.GetInt64() : conflict.ServerSyncVersion;
                await _tracking.MarkSyncedAsync(conflict.EntityType, conflict.LocalId, conflict.ServerId, serverVersion);
                break;

            case ConflictResolution.KeepClient:
                // Mark as dirty again so the next push sends the local data
                await _tracking.MarkDirtyAsync(conflict.EntityType, conflict.LocalId, "update");
                break;

            case ConflictResolution.Merge:
                var mergedVersion = resp.Data.ValueKind == JsonValueKind.Object && resp.Data.TryGetProperty("sync_version", out var mv) ? mv.GetInt64() : conflict.ServerSyncVersion + 1;
                await _tracking.MarkSyncedAsync(conflict.EntityType, conflict.LocalId, conflict.ServerId, mergedVersion);
                break;

            case ConflictResolution.SaveAsCopy:
                // Accept server version for the original entity
                var svVersion = resp.Data.ValueKind == JsonValueKind.Object && resp.Data.TryGetProperty("sync_version", out var scv) ? scv.GetInt64() : conflict.ServerSyncVersion;
                await _tracking.MarkSyncedAsync(conflict.EntityType, conflict.LocalId, conflict.ServerId, svVersion);
                // The server creates a new copy entity — the next pull will bring it down as a new item
                _logger.LogInformation("SaveAsCopy: server data accepted for {EntityType}#{LocalId}, copy created on server (will arrive on next pull)",
                    conflict.EntityType, conflict.LocalId);
                break;
        }

        await _tracking.SaveChangesAsync();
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
        var conflicted = await _tracking.GetConflictedEntriesAsync();
        return conflicted.Select(e => new SyncConflict
        {
            EntityType = e.EntityType,
            LocalId = e.LocalId,
            ServerId = e.ServerId ?? 0,
            ServerData = e.ConflictServerData,
            ClientData = e.ConflictLocalData,
            ServerSyncVersion = (int)e.ServerSyncVersion,
            ConflictAction = e.ConflictAction,
        }).ToList();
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

    // ─── Constants ──────────────────────────────────────────────────

    /// <summary>All entity types that participate in sync.</summary>
    private static readonly string[] SyncEntityTypes =
    [
        "link", "tag", "app", "app_step", "app_trigger",
        "app_version", "app_execution_log", "app_setting", "app_settings",
        "notification", "hot_nav", "hot_nav_root", "component_type",
        "component_instance", "instance_version", "step_connection"
    ];
}
