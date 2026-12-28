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
    private async Task<SyncResult> RunPeerAsync(bool push)
    {
        if (!await _syncLock.WaitAsync(TimeSpan.FromSeconds(5)))
            return new SyncResult { Success = false, Error = "Sync already in progress locally" };
        try
        {
            IsSyncing = true;
            var result = push ? await Peer.PushAsync() : await Peer.PullAsync();
            PeerSync.PeerSyncLog.Write("sync", $"{(push ? "Push" : "Pull")} to {_config.ApiBaseUrl}: " +
                (result.Success ? "ok" : "failed") + $", {result.PushedCount} sent, {result.PulledCount} received, {result.ConflictCount} conflict(s)" +
                (result.Error == null ? "." : $". {result.Error}"));
            if (result.Success) LastSyncTime = DateTime.UtcNow;
            foreach (var conflict in result.Conflicts) OnConflictDetected(conflict);
            OnSyncCompleted(result);
            return result;
        }
        catch (Exception ex)
        {
            PeerSync.PeerSyncLog.Error("sync", $"{(push ? "Push" : "Pull")} to {_config.ApiBaseUrl}", ex);
            var result = new SyncResult { Success = false, Error = ex.Message }; OnSyncCompleted(result); return result;
        }
        finally { IsSyncing = false; _syncLock.Release(); }
    }

    // ─── Push ───────────────────────────────────────────────────────

    public async Task<SyncResult> PushChangesAsync()
    {
        if (_config.UsePeerSync) return await RunPeerAsync(true);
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

                // 2b. Fetch actual entity data for each dirty entry (server needs the data, not just metadata)
                var entityDataMap = new Dictionary<(string, int), Dictionary<string, object?>>();
                if (_scopeFactory != null)
                {
                    using var scope = _scopeFactory.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();

                    foreach (var entry in dirtyEntries)
                    {
                        if (entry.PendingAction == "delete") continue; // deletes don't need data
                        var entityObj = await QueryEntityByTypeAndId(db, entry.EntityType, entry.LocalId);
                        if (entityObj != null)
                            entityDataMap[(entry.EntityType, entry.LocalId)] = EntityToDict(entityObj);
                    }
                }

                // 3. Build changes array for the API (including entity data)
                var changes = new List<object>();
                foreach (var entry in dirtyEntries)
                {
                    entityDataMap.TryGetValue((entry.EntityType, entry.LocalId), out var entData);
                    changes.Add(new
                    {
                        entity_type = entry.EntityType,
                        action = entry.PendingAction,
                        local_id = entry.LocalId,
                        client_sync_version = entry.ServerSyncVersion,
                        data = entData ?? new Dictionary<string, object?>(),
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
                _logger.LogInformation("Push sync complete: {Pushed} pushed, {Errors} errors, {Conflicts} conflicts",
                    result.PushedCount, result.ErrorCount, result.ConflictCount);
                SyncLog($"PUSH OK: pushed={result.PushedCount}, errors={result.ErrorCount}, conflicts={result.ConflictCount}");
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

    /// <summary>Appends a timestamped line to the sync debug log file.</summary>
    private static void SyncLog(string message)
    {
        try
        {
            var logPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                "WinWork", "sync_pull_debug.log");
            var dir = Path.GetDirectoryName(logPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);
            File.AppendAllText(logPath, $"[{DateTime.UtcNow:O}] {message}{Environment.NewLine}");
        }
        catch { /* best-effort logging */ }
    }

    public async Task<SyncResult> PullChangesAsync()
    {
        if (_config.UsePeerSync) return await RunPeerAsync(false);
        SyncLog("PULL START");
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
                try
                {
                    lastVersions[entityType] = await _tracking.GetMaxServerVersionAsync(entityType);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "GetMaxServerVersionAsync({EntityType}) failed", entityType);
                    lastVersions[entityType] = 0;
                }
            }

            var pullResp = await _api.PostJsonAsync("api/sync/pull", new
            {
                client_id = _config.ClientId,
                last_sync_versions = lastVersions,
            });

            if (!pullResp.Success)
            {
                SyncLog($"PULL FAILED: {pullResp.Error}");
                _logger.LogWarning("Pull request failed: {Error}", pullResp.Error);
                var result = new SyncResult { Success = false, Error = pullResp.Error };
                OnSyncCompleted(result);
                return result;
            }

            var data = pullResp.Data;
            var syncResult = new SyncResult { Success = true };

            JsonElement changes = default;
            var hasChanges = data.ValueKind == JsonValueKind.Object && data.TryGetProperty("changes", out changes);

            if (hasChanges)
            {
                if (_scopeFactory == null)
                {
                    _logger.LogWarning("No IServiceScopeFactory — cannot apply pulled data to local DB");
                }
                else
                {
                    using var scope = _scopeFactory.CreateScope();
                    var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
                    db.SkipSyncTracking = true; // Don't mark pulled entities as dirty

                    // Disable FK enforcement during sync — handles parent-child ordering and cross-type ID mapping
                    await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = OFF");

                    // ID mapping: when a UNIQUE field match has a different local ID,
                    // record the mapping so child entities can remap their FK references.
                    // Key: entityType → {mysqlId → actualLocalId}
                    var idMap = new Dictionary<string, Dictionary<int, int>>();

                    // Process entity types in SyncEntityTypes order (parents before children for FK deps)
                    foreach (var entityType in SyncEntityTypes)
                    {
                        if (!changes.TryGetProperty(entityType, out var entityChanges))
                            continue;

                        var changeCount = 0;
                        if (entityChanges.ValueKind == JsonValueKind.Array)
                            foreach (var _ in entityChanges.EnumerateArray()) changeCount++;

                        if (entityChanges.ValueKind != JsonValueKind.Array)
                            continue;

                        foreach (var change in entityChanges.EnumerateArray())
                        {
                            var serverId = change.TryGetProperty("server_id", out var sid) && sid.ValueKind == JsonValueKind.Number ? sid.GetInt32() : 0;
                            var localId = change.TryGetProperty("local_id", out var lid) && lid.ValueKind == JsonValueKind.Number ? lid.GetInt32() : 0;
                            var action = change.TryGetProperty("action", out var act) && act.ValueKind == JsonValueKind.String ? act.GetString() : "update";
                            var syncVersion = change.TryGetProperty("sync_version", out var sv) && sv.ValueKind == JsonValueKind.Number ? sv.GetInt64() : 0;

                            // Use MySQL entity ID (localId) for entity creation — ensures FK consistency
                            var entityId = localId > 0 ? localId : serverId;

                            // Check if this entity has local modifications too → conflict
                            var existingTracking = entityId > 0 ? await _tracking.GetAsync(entityType, entityId) : null;
                            if (existingTracking != null &&
                                existingTracking.Status is SyncStatus.PendingPush or SyncStatus.NewLocal)
                            {
                                var serverDataStr = change.TryGetProperty("data", out var sd) ? sd.GetRawText() : null;
                                await _tracking.MarkConflictedAsync(entityType, entityId, serverDataStr, existingTracking.ConflictLocalData, action);

                                var conflict = new SyncConflict
                                {
                                    EntityType = entityType,
                                    LocalId = entityId,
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
                                // No local conflict → apply change from server to local SQLite
                                try
                                {
                                    var entityData = change.TryGetProperty("data", out var ed) ? ed : (JsonElement?)null;
                                    var appliedLocalId = await ApplyServerChangeAsync(db, entityType, entityId, action!, entityData, idMap);
                                    var effectiveLocalId = appliedLocalId > 0 ? appliedLocalId : entityId;

                                    // Record ID mapping if the actual local ID differs from requested
                                    if (effectiveLocalId != entityId)
                                    {
                                        if (!idMap.ContainsKey(entityType))
                                            idMap[entityType] = new Dictionary<int, int>();
                                        idMap[entityType][entityId] = effectiveLocalId;
                                    }

                                    // Save each entity immediately to isolate constraint failures
                                    await db.SaveChangesAsync();

                                    await _tracking.MarkSyncedAsync(entityType, effectiveLocalId, serverId, syncVersion);
                                    syncResult.PulledCount++;
                                }
                                catch (Exception ex)
                                {
                                    var innerMsg = ex.InnerException?.Message ?? ex.Message;
                                    _logger.LogError(ex, "Failed to apply {Action} for {EntityType}#{ServerId}: {Error}", action, entityType, serverId, innerMsg);
                                    syncResult.Errors.Add($"Failed to apply {action} for {entityType}#{serverId}: {innerMsg}");
                                    syncResult.ErrorCount++;

                                    // Detach any unsaved entities to allow subsequent saves
                                    foreach (var entry in db.ChangeTracker.Entries())
                                    {
                                        if (entry.State == Microsoft.EntityFrameworkCore.EntityState.Added)
                                            entry.State = Microsoft.EntityFrameworkCore.EntityState.Detached;
                                        else if (entry.State == Microsoft.EntityFrameworkCore.EntityState.Modified)
                                            await entry.ReloadAsync();
                                    }
                                }
                            }
                        }
                    }

                    // Re-enable FK constraints
                    await db.Database.ExecuteSqlRawAsync("PRAGMA foreign_keys = ON");
                }
            }

            await _tracking.SaveChangesAsync();

            LastSyncTime = DateTime.UtcNow;
            _logger.LogInformation("Pull sync complete: {Pulled} pulled, {Errors} errors, {Conflicts} conflicts",
                syncResult.PulledCount, syncResult.ErrorCount, syncResult.ConflictCount);
            SyncLog($"PULL OK: pulled={syncResult.PulledCount}, errors={syncResult.ErrorCount}, conflicts={syncResult.ConflictCount}");
            OnSyncCompleted(syncResult);
            return syncResult;
        }
        catch (Exception ex)
        {
            SyncLog($"PULL EXCEPTION: {ex.GetType().Name}: {ex.Message}");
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
        // Continue with pull even if push fails due to lock — we can still pull. With a paired device, a few
        // items it refused must not stop everything else from arriving either.
        if (!pushResult.Success && !pushResult.LockedByOtherClient && !(_config.UsePeerSync && pushResult.ErrorCount > 0))
            return pushResult;

        var pullResult = await PullChangesAsync();

        return new SyncResult
        {
            Success = pullResult.Success && !(_config.UsePeerSync && pushResult.ErrorCount > 0),
            PushedCount = pushResult.PushedCount,
            PulledCount = pullResult.PulledCount,
            ConflictCount = pushResult.ConflictCount + pullResult.ConflictCount,
            ErrorCount = pushResult.ErrorCount + pullResult.ErrorCount,
            Conflicts = pushResult.Conflicts.Concat(pullResult.Conflicts).ToList(),
            Errors = pushResult.Errors.Concat(pullResult.Errors).ToList(),
            LockedByOtherClient = pushResult.LockedByOtherClient,
            LockHeldBy = pushResult.LockHeldBy,
        };
    }

    // ─── Full Upload (initial local → server migration) ─────────────

    public async Task<SyncResult> FullUploadAsync()
    {
        if (_config.UsePeerSync) return await PushChangesAsync();
        if (!await _syncLock.WaitAsync(TimeSpan.FromSeconds(5)))
            return new SyncResult { Success = false, Error = "Sync already in progress" };

        try
        {
            IsSyncing = true;
            _logger.LogInformation("Starting full upload (local → server)...");

            // Gather all local data first
            var entities = await GatherLocalEntitiesAsync();
            if (entities.Count == 0)
            {
                _logger.LogInformation("No local data to upload.");
                var emptyResult = new SyncResult { Success = true, PushedCount = 0 };
                OnSyncCompleted(emptyResult);
                return emptyResult;
            }

            int totalEntities = entities.Values.Sum(list => list.Count);
            _logger.LogInformation("Gathered {Count} entities across {Types} types for full upload.",
                totalEntities, entities.Count);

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
                    entities,
                });

                // Parse response to count items uploaded
                int totalUploaded = 0;
                if (resp.Success && resp.Data is JsonElement data)
                {
                    if (data.TryGetProperty("results", out var results))
                    {
                        foreach (var entityResult in results.EnumerateObject())
                        {
                            if (entityResult.Value.TryGetProperty("created", out var created))
                                totalUploaded += created.GetInt32();
                        }
                    }
                }

                var result = new SyncResult
                {
                    Success = resp.Success,
                    PushedCount = totalUploaded,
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
        entities["app_settings"] = await SafeQuery("app_settings", () => db.AppSettings.AsNoTracking().ToListAsync());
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

    /// <summary>
    /// Applies a server change (create/update/delete) to the local SQLite database.
    /// The entityId parameter should be the MySQL entity ID (localId) for FK consistency.
    /// The idMap provides MySQL→local ID mappings for remapping FK references.
    /// Returns the local ID of the affected entity (for tracking purposes).
    /// </summary>
    private async Task<int> ApplyServerChangeAsync(WinWorkDbContext db, string entityType, int entityId, string action, JsonElement? entityData, Dictionary<string, Dictionary<int, int>> idMap)
    {
        if (action == "delete")
        {
            return await DeleteLocalEntityAsync(db, entityType, entityId);
        }

        if (entityData == null || entityData.Value.ValueKind != JsonValueKind.Object)
        {
            _logger.LogWarning("No entity data for {Action} {EntityType}#{EntityId}", action, entityType, entityId);
            return 0;
        }

        // Get model type for this entity type
        var modelType = GetModelType(entityType);
        if (modelType == null)
        {
            _logger.LogWarning("Unknown entity type: {EntityType}", entityType);
            return 0;
        }

        if (action == "create" || action == "update")
        {
            // 1. Check if entity already exists locally by same ID
            var existing = await QueryEntityByTypeAndIdTracked(db, entityType, entityId);

            // 2. If not found by ID, check by UNIQUE fields (handles pre-existing/seeded data)
            if (existing == null)
            {
                existing = await FindEntityByUniqueFields(db, entityType, entityData.Value);
                if (existing != null)
                {
                    // UNIQUE field match found — will update existing entity instead of creating new
                }
            }

            if (existing != null)
            {
                // Entity exists — update its data from server
                var createdAt = (existing as Link)?.CreatedAt;
                ApplyJsonToEntity(existing, entityData.Value, modelType);
                if (existing is Link existingLink && createdAt.HasValue)
                    existingLink.CreatedAt = createdAt.Value;
                RemapForeignKeys(existing, entityType, modelType, idMap);
                var actualId = (int)(existing.GetType().GetProperty("Id")?.GetValue(existing) ?? entityId);
                return actualId;
            }

            // Create new entity
            var newEntity = Activator.CreateInstance(modelType)!;
            ApplyJsonToEntity(newEntity, entityData.Value, modelType);
            RemapForeignKeys(newEntity, entityType, modelType, idMap);

            // Set the ID to match MySQL entity ID for FK cross-reference consistency
            var idProp = modelType.GetProperty("Id");
            if (idProp != null)
                idProp.SetValue(newEntity, entityId);

            db.Add(newEntity);
            return entityId;
        }

        return 0;
    }

    /// <summary>
    /// FK field → referenced entity type mapping for ID remapping during sync.
    /// </summary>
    private static readonly Dictionary<(string entityType, string propertyName), string> FkFieldMapping = new()
    {
        { ("link", "ParentId"), "link" },
        { ("app_step", "AppId"), "app" },
        { ("app_step", "ComponentInstanceId"), "component_instance" },
        { ("app_trigger", "AppId"), "app" },
        { ("app_version", "AppId"), "app" },
        { ("app_setting", "AppId"), "app" },
        { ("app_execution_log", "AppId"), "app" },
        { ("component_instance", "ComponentTypeId"), "component_type" },
        { ("instance_version", "ComponentInstanceId"), "component_instance" },
        { ("step_connection", "FromStepId"), "app_step" },
        { ("step_connection", "ToStepId"), "app_step" },
    };

    /// <summary>
    /// Remaps FK fields on an entity using the ID mapping built during sync.
    /// For example, if ComponentType MySQL#143 mapped to local#3,
    /// ComponentInstance.ComponentTypeId=143 is remapped to 3.
    /// </summary>
    private void RemapForeignKeys(object entity, string entityType, Type modelType, Dictionary<string, Dictionary<int, int>> idMap)
    {
        foreach (var ((fkEntityType, propName), referencedType) in FkFieldMapping)
        {
            if (fkEntityType != entityType) continue;
            if (!idMap.TryGetValue(referencedType, out var typeMap) || typeMap.Count == 0) continue;

            var prop = modelType.GetProperty(propName);
            if (prop == null) continue;

            var currentValue = prop.GetValue(entity);
            if (currentValue == null) continue;

            int currentId;
            if (prop.PropertyType == typeof(int))
                currentId = (int)currentValue;
            else if (prop.PropertyType == typeof(int?))
                currentId = ((int?)currentValue).GetValueOrDefault();
            else
                continue;

            if (currentId > 0 && typeMap.TryGetValue(currentId, out var mappedId))
            {
                prop.SetValue(entity, prop.PropertyType == typeof(int?) ? (int?)mappedId : mappedId);
            }
        }
    }

    /// <summary>
    /// Finds an entity by its UNIQUE constraint fields (Name, Key, etc.)
    /// Used as a fallback when entity doesn't exist by ID but may exist with same unique values.
    /// </summary>
    private static async Task<object?> FindEntityByUniqueFields(WinWorkDbContext db, string entityType, JsonElement entityData)
    {
        return entityType switch
        {
            "tag" => entityData.TryGetProperty("name", out var tagName) && tagName.ValueKind == JsonValueKind.String
                ? await db.Tags.FirstOrDefaultAsync(t => t.Name == tagName.GetString())
                : null,
            "app_settings" => entityData.TryGetProperty("key", out var settingsKey) && settingsKey.ValueKind == JsonValueKind.String
                ? await db.AppSettings.FirstOrDefaultAsync(s => s.Key == settingsKey.GetString())
                : null,
            "component_type" => entityData.TryGetProperty("name", out var ctName) && ctName.ValueKind == JsonValueKind.String
                ? await db.ComponentTypes.FirstOrDefaultAsync(ct => ct.Name == ctName.GetString())
                : null,
            "component_instance" => entityData.TryGetProperty("name", out var ciName) && ciName.ValueKind == JsonValueKind.String
                ? await db.ComponentInstances.FirstOrDefaultAsync(ci => ci.Name == ciName.GetString())
                : null,
            _ => null,
        };
    }

    /// <summary>
    /// Deletes an entity from the local database by type and ID.
    /// </summary>
    private async Task<int> DeleteLocalEntityAsync(WinWorkDbContext db, string entityType, int id)
    {
        var entity = await QueryEntityByTypeAndIdTracked(db, entityType, id);
        if (entity != null)
        {
            db.Remove(entity);
            _logger.LogInformation("Deleted local {EntityType}#{Id}", entityType, id);
        }
        return id;
    }

    /// <summary>
    /// Like QueryEntityByTypeAndId but WITHOUT AsNoTracking so EF Core can track changes.
    /// </summary>
    private static async Task<object?> QueryEntityByTypeAndIdTracked(WinWorkDbContext db, string entityType, int localId)
    {
        return entityType switch
        {
            "link"               => await db.Links.FirstOrDefaultAsync(e => e.Id == localId),
            "tag"                => await db.Tags.FirstOrDefaultAsync(e => e.Id == localId),
            "app"                => await db.Apps.FirstOrDefaultAsync(e => e.Id == localId),
            "app_step"           => await db.AppSteps.FirstOrDefaultAsync(e => e.Id == localId),
            "app_trigger"        => await db.AppTriggers.FirstOrDefaultAsync(e => e.Id == localId),
            "app_version"        => await db.AppVersions.FirstOrDefaultAsync(e => e.Id == localId),
            "app_execution_log"  => await db.AppExecutionLogs.FirstOrDefaultAsync(e => e.Id == localId),
            "app_setting"        => await db.AppSpecificSettings.FirstOrDefaultAsync(e => e.Id == localId),
            "app_settings"       => await db.AppSettings.FirstOrDefaultAsync(e => e.Id == localId),
            "notification"       => await db.Notifications.FirstOrDefaultAsync(e => e.Id == localId),
            "hot_nav"            => await db.HotNavs.FirstOrDefaultAsync(e => e.Id == localId),
            "hot_nav_root"       => await db.HotNavRoots.FirstOrDefaultAsync(e => e.Id == localId),
            "component_type"     => await db.ComponentTypes.FirstOrDefaultAsync(e => e.Id == localId),
            "component_instance" => await db.ComponentInstances.FirstOrDefaultAsync(e => e.Id == localId),
            "instance_version"   => await db.InstanceVersions.FirstOrDefaultAsync(e => e.Id == localId),
            "step_connection"    => await db.StepConnections.FirstOrDefaultAsync(e => e.Id == localId),
            _ => null,
        };
    }

    /// <summary>
    /// Apply JSON properties (snake_case) from server data to a local C# entity (PascalCase).
    /// </summary>
    private void ApplyJsonToEntity(object entity, JsonElement jsonData, Type modelType)
    {
        var properties = modelType.GetProperties(BindingFlags.Public | BindingFlags.Instance);
        var propMap = new Dictionary<string, PropertyInfo>(StringComparer.OrdinalIgnoreCase);

        foreach (var prop in properties)
        {
            if (prop.GetSetMethod() == null) continue;

            var type = prop.PropertyType;
            // Skip navigation properties (collections, entity references)
            if (type != typeof(string) && typeof(System.Collections.IEnumerable).IsAssignableFrom(type))
                continue;
            var underlyingType = Nullable.GetUnderlyingType(type) ?? type;
            if (underlyingType.Namespace == "WinWork.Models" && !underlyingType.IsEnum)
                continue;

            propMap[ToSnakeCase(prop.Name)] = prop;
        }

        foreach (var jsonProp in jsonData.EnumerateObject())
        {
            var key = jsonProp.Name;
            // Skip 'id' — we set it explicitly and 'user_id' isn't in local models
            if (key == "id" || key == "user_id") continue;
            // Skip relationship fields like 'tags', 'roots', 'link_tags'
            if (key == "tags" || key == "roots" || key == "link_tags" || key == "steps" || key == "connections") continue;

            if (!propMap.TryGetValue(key, out var prop)) continue;

            try
            {
                var value = ConvertJsonValue(jsonProp.Value, prop.PropertyType);
                prop.SetValue(entity, value);
            }
            catch (Exception ex)
            {
                _logger.LogDebug("Failed to set {Property} on {Type}: {Error}", key, modelType.Name, ex.Message);
            }
        }
    }

    /// <summary>
    /// Converts a System.Text.Json JsonElement value to the target CLR type.
    /// </summary>
    private static object? ConvertJsonValue(JsonElement element, Type targetType)
    {
        var underlyingType = Nullable.GetUnderlyingType(targetType) ?? targetType;

        if (element.ValueKind == JsonValueKind.Null || element.ValueKind == JsonValueKind.Undefined)
            return targetType.IsValueType && Nullable.GetUnderlyingType(targetType) == null
                ? Activator.CreateInstance(targetType)
                : null;

        if (underlyingType == typeof(string))
            return element.GetString();

        if (underlyingType == typeof(int))
            return element.GetInt32();

        if (underlyingType == typeof(long))
            return element.GetInt64();

        if (underlyingType == typeof(bool))
            return element.GetBoolean();

        if (underlyingType == typeof(double))
            return element.GetDouble();

        if (underlyingType == typeof(float))
            return element.GetSingle();

        if (underlyingType == typeof(decimal))
            return element.GetDecimal();

        if (underlyingType == typeof(DateTime))
        {
            if (element.ValueKind == JsonValueKind.String)
            {
                var str = element.GetString();
                if (DateTime.TryParse(str, out var dt))
                    return dt.ToUniversalTime();
            }
            return DateTime.UtcNow;
        }

        if (underlyingType.IsEnum)
        {
            if (element.ValueKind == JsonValueKind.Number)
                return Enum.ToObject(underlyingType, element.GetInt32());
            if (element.ValueKind == JsonValueKind.String)
            {
                var str = element.GetString();
                if (Enum.TryParse(underlyingType, str, true, out var enumVal))
                    return enumVal;
            }
            return Activator.CreateInstance(underlyingType);
        }

        // For complex types, store as raw JSON string if the target is string
        if (underlyingType == typeof(string))
            return element.GetRawText();

        return null;
    }

    /// <summary>
    /// Returns the CLR model type for a given entity type name.
    /// </summary>
    private static Type? GetModelType(string entityType)
    {
        return entityType switch
        {
            "link"               => typeof(Link),
            "tag"                => typeof(Tag),
            "app"                => typeof(App),
            "app_step"           => typeof(AppStep),
            "app_trigger"        => typeof(AppTrigger),
            "app_version"        => typeof(AppVersion),
            "app_execution_log"  => typeof(AppExecutionLog),
            "app_setting"        => typeof(AppSetting),
            "app_settings"       => typeof(AppSettings),
            "notification"       => typeof(Notification),
            "hot_nav"            => typeof(HotNav),
            "hot_nav_root"       => typeof(HotNavRoot),
            "component_type"     => typeof(ComponentType),
            "component_instance" => typeof(ComponentInstance),
            "instance_version"   => typeof(InstanceVersion),
            "step_connection"    => typeof(StepConnection),
            _ => null,
        };
    }

    /// <summary>
    /// Fetches a single entity from the local SQLite database by its entity type name and local Id.
    /// Returns null if not found or if the entity type is unknown.
    /// </summary>
    private static async Task<object?> QueryEntityByTypeAndId(WinWorkDbContext db, string entityType, int localId)
    {
        return entityType switch
        {
            "link"               => await db.Links.AsNoTracking().FirstOrDefaultAsync(e => e.Id == localId),
            "tag"                => await db.Tags.AsNoTracking().FirstOrDefaultAsync(e => e.Id == localId),
            "app"                => await db.Apps.AsNoTracking().FirstOrDefaultAsync(e => e.Id == localId),
            "app_step"           => await db.AppSteps.AsNoTracking().FirstOrDefaultAsync(e => e.Id == localId),
            "app_trigger"        => await db.AppTriggers.AsNoTracking().FirstOrDefaultAsync(e => e.Id == localId),
            "app_version"        => await db.AppVersions.AsNoTracking().FirstOrDefaultAsync(e => e.Id == localId),
            "app_execution_log"  => await db.AppExecutionLogs.AsNoTracking().FirstOrDefaultAsync(e => e.Id == localId),
            "app_setting"        => await db.AppSpecificSettings.AsNoTracking().FirstOrDefaultAsync(e => e.Id == localId),
            "app_settings"       => await db.AppSettings.AsNoTracking().FirstOrDefaultAsync(e => e.Id == localId),
            "notification"       => await db.Notifications.AsNoTracking().FirstOrDefaultAsync(e => e.Id == localId),
            "hot_nav"            => await db.HotNavs.AsNoTracking().FirstOrDefaultAsync(e => e.Id == localId),
            "hot_nav_root"       => await db.HotNavRoots.AsNoTracking().FirstOrDefaultAsync(e => e.Id == localId),
            "component_type"     => await db.ComponentTypes.AsNoTracking().FirstOrDefaultAsync(e => e.Id == localId),
            "component_instance" => await db.ComponentInstances.AsNoTracking().FirstOrDefaultAsync(e => e.Id == localId),
            "instance_version"   => await db.InstanceVersions.AsNoTracking().FirstOrDefaultAsync(e => e.Id == localId),
            "step_connection"    => await db.StepConnections.AsNoTracking().FirstOrDefaultAsync(e => e.Id == localId),
            _ => null,
        };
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
        if (_config.UsePeerSync)
        {
            await _syncLock.WaitAsync();
            try { await Peer.ResolveAsync(conflict, resolution, mergedData); }
            finally { _syncLock.Release(); }
            return;
        }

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
        if (_config.UsePeerSync && _scopeFactory != null)
        {
            using var scope = _scopeFactory.CreateScope();
            var entries = await scope.ServiceProvider.GetRequiredService<WinWorkDbContext>().SyncTrackingEntries.AsNoTracking().Where(e => e.Status == SyncStatus.Conflicted).ToListAsync();
            return entries.Select(PeerSync.PeerReplication.Conflict).ToList();
        }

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
