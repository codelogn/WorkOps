using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Data;
using WinWork.Models;

namespace WinWork.Core.PeerSync;

/// <summary>Peer-specific identity/cursor adapter behind the existing SyncService UI and timer.
/// Flask retains its existing behavior. Separate pull cursors prevent a newly acknowledged
/// push version from skipping an older, unseen host edit.</summary>
internal sealed class PeerReplication(IRemoteApiClient api, IStorageConfiguration config, IServiceScopeFactory scopes)
{
    public async Task<SyncResult> PushAsync()
    {
        var result = new SyncResult { Success = true };
        var locked = await api.PostJsonAsync("api/sync/lock", new { client_id = config.ClientId, ttl_seconds = 120 });
        if (!locked.Success) return LockFailure(locked);
        try
        {
            // A large library goes in several requests. An item whose folder comes later in the list is refused at
            // first, so refused items are tried again as long as something else got through.
            var done = new HashSet<(string, int)>();
            var refused = new Dictionary<(string, int), string>();
            var progress = 0;
            while (true)
            {
                var (sentCount, applied) = await PushBatchAsync(result, done, refused);
                progress += applied;
                if (sentCount > 0)
                {
                    await api.PostJsonAsync("api/sync/lock/heartbeat", new { client_id = config.ClientId });
                    if (result.Success) continue;
                    return result;
                }
                if (refused.Count == 0 || progress == 0) break;
                foreach (var key in refused.Keys) done.Remove(key);
                refused.Clear(); progress = 0;
            }
            foreach (var error in refused.Values) AddError(result, error);
            return result;
        }
        finally { await api.DeleteAsync<JsonElement>($"api/sync/lock?client_id={Uri.EscapeDataString(config.ClientId ?? "")}"); }
    }

    internal const int BatchItems = 200;
    internal const int BatchBytes = 2 * 1024 * 1024;

    /// <summary>Sends the next items that were not tried yet. Returns how many were sent and how many were stored.</summary>
    private async Task<(int Sent, int Applied)> PushBatchAsync(SyncResult result, HashSet<(string, int)> done, Dictionary<(string, int), string> refused)
    {
        var applied = 0; var bytes = 0;
        var sent = new Dictionary<(string, int), DateTime?>();
        var changes = new List<object>();
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
            var entries = await db.SyncTrackingEntries.AsNoTracking().ToListAsync();
            var firstSync = await PeerSql.Number(db, "SELECT COUNT(*) FROM PeerSyncCursors") == 0;
            var order = PeerSyncSchema.EntityTypes.Keys.ToList();
            foreach (var entry in entries.Where(e => e.Status is SyncStatus.NewLocal or SyncStatus.PendingPush)
                .Where(e => !done.Contains((e.EntityType, e.LocalId)))
                .OrderBy(e => order.IndexOf(e.EntityType)).ThenBy(e => e.LocalId))
            {
                if (changes.Count >= BatchItems || bytes >= BatchBytes) break;
                done.Add((entry.EntityType, entry.LocalId));
                if (!PeerSyncSchema.EntityTypes.ContainsKey(entry.EntityType) || !PeerEntityCodec.IsSharedType(entry.EntityType)) continue;
                var entity = await PeerEntityCodec.Find(db, entry.EntityType, entry.LocalId);
                if (entity != null && !PeerEntityCodec.IsShared(entity)) continue;
                if (entity == null && entry.PendingAction != "delete") { PeerSyncLog.Write("sync", $"{entry.EntityType}#{entry.LocalId} no longer exists here; skipped."); continue; }
                var refs = new Dictionary<string, int>();
                if (entity != null) foreach (var (field, target, id) in PeerEntityCodec.References(db, entity))
                {
                    var known = entries.FirstOrDefault(e => e.EntityType == target && e.LocalId == id)?.ServerId;
                    if (known > 0) refs[field] = known.Value;
                }
                var data = entity == null ? null : PeerEntityCodec.Data(db, entity);
                bytes += data == null ? 0 : JsonSerializer.SerializeToUtf8Bytes(data).Length;
                changes.Add(new { entity_type = entry.EntityType, local_id = entry.LocalId, server_id = entry.ServerId,
                    action = entry.PendingAction, client_sync_version = entry.ServerSyncVersion,
                    data, references = refs, first_sync = firstSync });
                sent[(entry.EntityType, entry.LocalId)] = entry.LocalModifiedAt;
            }
        }
        if (changes.Count == 0) return (0, 0);
        var response = await api.PostJsonAsync("api/sync/push", new { client_id = config.ClientId, changes });
        if (!response.Success) { result.Success = false; result.Error = response.Error; return (changes.Count, applied); }
        foreach (var item in response.Data.GetProperty("results").EnumerateArray())
        {
            var type = PeerSyncStore.Text(item, "entity_type"); var id = PeerSyncStore.Int(item, "local_id");
            using var scope = scopes.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
            var tracking = await db.SyncTrackingEntries.SingleAsync(e => e.EntityType == type && e.LocalId == id);
            var status = PeerSyncStore.Text(item, "status");
            if (status == "applied")
            {
                tracking.ServerId = PeerSyncStore.Int(item, "server_id"); tracking.ServerSyncVersion = PeerSyncStore.Long(item, "server_sync_version");
                tracking.LastPushedAt = DateTime.UtcNow;
                // Do not lose a desktop edit made while the request was in flight.
                if (tracking.LocalModifiedAt == sent[(type, id)]) tracking.Status = SyncStatus.Synced;
                result.PushedCount++; applied++;
            }
            else if (status == "conflict")
            {
                tracking.ServerId = PeerSyncStore.Int(item, "server_id"); tracking.ServerSyncVersion = PeerSyncStore.Long(item, "server_sync_version");
                tracking.Status = SyncStatus.Conflicted; tracking.ConflictServerData = item.GetProperty("conflict_data").GetRawText();
                tracking.ConflictAction = PeerSyncStore.Text(item, "conflict_action");
                var local = await PeerEntityCodec.Find(db, type, id);
                tracking.ConflictLocalData = local == null ? "null" : JsonSerializer.Serialize(PeerEntityCodec.Data(db, local));
                result.Conflicts.Add(Conflict(tracking)); result.ConflictCount++;
            }
            else refused[(type, id)] = $"{type}#{id}: {PeerSyncStore.Text(item, "error")}";
            await db.SaveChangesAsync();
        }
        return (changes.Count, applied);
    }

    public async Task<SyncResult> PullAsync()
    {
        var result = new SyncResult { Success = true };
        var cursors = new Dictionary<string, long>();
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
            foreach (var row in await PeerSql.Query(db, "SELECT EntityType,Version FROM PeerSyncCursors")) cursors[(string)row[0]] = Convert.ToInt64(row[1]);
        }
        var response = await api.PostJsonAsync("api/sync/pull", new { client_id = config.ClientId, last_sync_versions = cursors });
        if (!response.Success) return new SyncResult { Success = false, Error = response.Error };
        var pending = new Dictionary<(string Type, int Id), JsonElement>();
        foreach (var type in response.Data.GetProperty("changes").EnumerateObject())
            if (PeerSyncSchema.EntityTypes.ContainsKey(type.Name)) foreach (var change in type.Value.EnumerateArray())
                pending[(type.Name, PeerSyncStore.Int(change, "server_id"))] = change;
        var done = new HashSet<(string, int)>(); var visiting = new HashSet<(string, int)>(); var failedTypes = new HashSet<string>();
        // A parent may have a newer version than its child. Traverse FK dependencies rather
        // than trusting network/clock order; never disable SQLite foreign-key constraints.
        async Task Apply(string type, int serverId)
        {
            var key = (type, serverId); if (done.Contains(key)) return;
            if (!visiting.Add(key)) throw new InvalidOperationException("Cyclic peer references require manual repair.");
            var change = pending[key]; var action = PeerSyncStore.Text(change, "action");
            if (action != "delete")
            {
                using var inspectScope = scopes.CreateScope(); var inspectDb = inspectScope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
                var preview = Activator.CreateInstance(PeerEntityCodec.TypeFor(type))!;
                PeerEntityCodec.Apply(inspectDb, preview, change.GetProperty("data"));
                foreach (var (_, target, targetId) in PeerEntityCodec.References(inspectDb, preview))
                    if (pending.ContainsKey((target, targetId)) && !visiting.Contains((target, targetId))) await Apply(target, targetId);
            }
            using var scope = scopes.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>(); db.SkipSyncTracking = true;
            using var tx = await db.Database.BeginTransactionAsync();
            var tracking = await db.SyncTrackingEntries.SingleOrDefaultAsync(e => e.EntityType == type && e.ServerId == serverId);
            var version = PeerSyncStore.Long(change, "sync_version");
            if (tracking?.Status == SyncStatus.Synced && tracking.ServerSyncVersion >= version) { done.Add(key); visiting.Remove(key); return; }
            var entity = tracking != null ? await PeerEntityCodec.Find(db, type, tracking.LocalId) : null;
            if (tracking == null && action != "delete")
            {
                entity = await PeerEntityCodec.FindUnique(db, type, change.GetProperty("data"));
                if (entity != null)
                {
                    var localId = PeerEntityCodec.Id(entity);
                    tracking = await db.SyncTrackingEntries.SingleOrDefaultAsync(e => e.EntityType == type && e.LocalId == localId);
                    if (tracking != null && tracking.ServerId is > 0 && tracking.ServerId != serverId)
                        throw new InvalidOperationException("Unique name collides with another synced entity; rename the local item first.");
                    if (tracking != null) tracking.ServerId = serverId;
                }
            }

            if (tracking != null && tracking.Status is SyncStatus.PendingPush or SyncStatus.NewLocal or SyncStatus.Conflicted)
            {
                tracking.Status = SyncStatus.Conflicted; tracking.ServerSyncVersion = version;
                tracking.ConflictServerData = action == "delete" ? "null" : change.GetProperty("data").GetRawText();
                tracking.ConflictLocalData = entity == null ? "null" : JsonSerializer.Serialize(PeerEntityCodec.Data(db, entity));
                tracking.ConflictAction = action;
                result.Conflicts.Add(Conflict(tracking)); result.ConflictCount++; failedTypes.Add(type);
            }
            else
            {
                if (action == "delete") { if (entity != null) db.Remove(entity); }
                else
                {
                    var isNew = entity == null; entity ??= Activator.CreateInstance(PeerEntityCodec.TypeFor(type))!;
                    PeerEntityCodec.Apply(db, entity, change.GetProperty("data"));
                    foreach (var (field, target, hostId) in PeerEntityCodec.References(db, entity).ToArray())
                    {
                        var parent = await db.SyncTrackingEntries.AsNoTracking().SingleOrDefaultAsync(e => e.EntityType == target && e.ServerId == hostId);
                        if (parent == null || await PeerEntityCodec.Find(db, target, parent.LocalId) == null)
                            throw new InvalidOperationException($"Missing peer parent {target}#{hostId}.");
                        PeerEntityCodec.SetReference(db, entity, field, parent.LocalId);
                    }
                    if (isNew) db.Add(entity);
                }
                await db.SaveChangesAsync();
                if (tracking == null)
                {
                    // Deleted unknown records need no local tombstone; their version is kept
                    // in the pull cursor, not a fabricated colliding local entity identity.
                    if (entity == null) { await tx.CommitAsync(); done.Add(key); visiting.Remove(key); return; }
                    tracking = new SyncTrackingEntry { EntityType = type, LocalId = PeerEntityCodec.Id(entity), ServerId = serverId };
                    db.SyncTrackingEntries.Add(tracking);
                }
                tracking.Status = SyncStatus.Synced; tracking.ServerSyncVersion = version; tracking.LastPulledAt = DateTime.UtcNow; tracking.IsDeleted = action == "delete";
                result.PulledCount++;
            }
            await db.SaveChangesAsync(); await tx.CommitAsync(); done.Add(key); visiting.Remove(key);
        }
        foreach (var key in pending.Keys)
        {
            try { await Apply(key.Type, key.Id); }
            catch (Exception ex) { failedTypes.Add(key.Type); visiting.Clear(); AddError(result, $"{key.Type}#{key.Id}: {ex.GetBaseException().Message}"); }
        }
        using (var scope = scopes.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
            foreach (var current in response.Data.GetProperty("current_versions").EnumerateObject())
                if (!failedTypes.Contains(current.Name)) await PeerSql.Execute(db, "INSERT INTO PeerSyncCursors VALUES($p0,$p1) ON CONFLICT(EntityType) DO UPDATE SET Version=excluded.Version", current.Name, current.Value.GetInt64());
        }
        return result;
    }
    public async Task ResolveAsync(SyncConflict conflict, ConflictResolution resolution, object? mergedData)
    {
        if (resolution == ConflictResolution.SaveAsCopy) throw new InvalidOperationException("LAN peers support Keep Server, Keep Client, and Merge. Copy an item locally before resolving if you need both.");
        var locked = await api.PostJsonAsync("api/sync/lock", new { client_id = config.ClientId, ttl_seconds = 60 });
        if (!locked.Success) throw new InvalidOperationException(locked.Error ?? "Sync is locked by another client.");
        try
        {
            var response = await api.PostJsonAsync("api/sync/resolve-conflict", new { client_id = config.ClientId, entity_type = conflict.EntityType,
                entity_id = conflict.ServerId, client_sync_version = conflict.ServerSyncVersion, resolution = resolution.ToString().ToLowerInvariant(), merged_data = mergedData });
            if (!response.Success) throw new InvalidOperationException(response.Error);
            using var scope = scopes.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>(); db.SkipSyncTracking = true;
            using var tx = await db.Database.BeginTransactionAsync();
            var tracking = await db.SyncTrackingEntries.SingleAsync(e => e.EntityType == conflict.EntityType && e.LocalId == conflict.LocalId);
            if (tracking.Status != SyncStatus.Conflicted || tracking.ServerSyncVersion != conflict.ServerSyncVersion)
                throw new InvalidOperationException("The local item changed during conflict resolution. Sync and review it again before replacing local data.");
            var action = PeerSyncStore.Text(response.Data, "action"); var entity = await PeerEntityCodec.Find(db, conflict.EntityType, conflict.LocalId);
            if (resolution != ConflictResolution.KeepClient)
            {
                if (action == "delete") { if (entity != null) db.Remove(entity); }
                else
                {
                    bool added = entity == null; entity ??= Activator.CreateInstance(PeerEntityCodec.TypeFor(conflict.EntityType))!;
                    PeerEntityCodec.Apply(db, entity, response.Data.GetProperty("data"));
                    // Resolve has the same host-ID payload as pull; never write canonical
                    // foreign keys directly into a client's unrelated integer ID namespace.
                    foreach (var (field, target, hostId) in PeerEntityCodec.References(db, entity).ToArray())
                    {
                        var parent = await db.SyncTrackingEntries.SingleOrDefaultAsync(e => e.EntityType == target && e.ServerId == hostId)
                            ?? throw new InvalidOperationException("Pull peer parent data before resolving this conflict.");
                        PeerEntityCodec.SetReference(db, entity, field, parent.LocalId);
                    }
                    if (added) { PeerEntityCodec.SetId(entity, conflict.LocalId); db.Add(entity); }
                }
            }
            tracking.ServerSyncVersion = PeerSyncStore.Long(response.Data, "sync_version");
            tracking.Status = resolution == ConflictResolution.KeepClient ? SyncStatus.PendingPush : SyncStatus.Synced;
            if (resolution == ConflictResolution.KeepClient && action == "delete")
                throw new InvalidOperationException("The host deleted this item. Copy it locally and keep the server deletion before syncing the copy.");
            tracking.ConflictServerData = null; tracking.ConflictLocalData = null; tracking.ConflictAction = null;
            await db.SaveChangesAsync(); await tx.CommitAsync();
        }
        finally { await api.DeleteAsync<JsonElement>($"api/sync/lock?client_id={Uri.EscapeDataString(config.ClientId ?? "")}"); }
    }
    internal static SyncConflict Conflict(SyncTrackingEntry e) => new() { EntityType = e.EntityType, LocalId = e.LocalId, ServerId = e.ServerId ?? 0,
        ServerSyncVersion = checked((int)e.ServerSyncVersion), ServerData = e.ConflictServerData, ClientData = e.ConflictLocalData, ConflictAction = e.ConflictAction };
    private static void AddError(SyncResult r, string error) { r.Success = false; r.ErrorCount++; r.Errors.Add(error); PeerSyncLog.Write("sync", error); }
    private static SyncResult LockFailure(ApiResponse<JsonElement> response)
    {
        PeerSyncLog.Write("sync", $"Sync lock: HTTP {response.StatusCode} {response.Error}");
        return new() { Success = false, Error = response.Error ?? "Sync lock unavailable.", LockedByOtherClient = response.StatusCode == 409 };
    }
}
