using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Core.Interfaces;
using WinWork.Data;
using WinWork.Models;

namespace WinWork.Core.PeerSync;

/// <summary>Identity and cursors behind SyncService, for a paired device and for the remote server (apps/web) alike.
/// Separate pull cursors prevent a newly acknowledged push version from skipping an older, unseen edit of another device.
/// The remote server also names its library. When that changes, everything there was replaced and this library starts over.</summary>
internal sealed class PeerReplication(IRemoteApiClient api, IStorageConfiguration config, IServiceScopeFactory scopes)
{
    /// <summary>What the remote server must speak. Older ones match items by each PC's own numbers, which loses changes.</summary>
    internal const int ServerProtocol = 2;
    internal const string OldServer = "The server runs an older WorkOps version. Update the server, then sync again. Nothing was changed, and your changes stay on this PC until then.";
    private readonly bool _remote = !config.UsePeerSync;
    private int? Protocol => _remote ? ServerProtocol : null; // Left out of the request for a paired device.
    private string? _library;

    private async Task<ApiResponse<JsonElement>> LockAsync(int seconds)
    {
        long? seen = null;
        if (_remote)
        {
            using var scope = scopes.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
            seen = await PeerSql.Number(db, "SELECT COALESCE(MAX(Version),0) FROM PeerSyncCursors");
        }
        return await api.PostJsonAsync("api/sync/lock", new { protocol = Protocol, client_id = config.ClientId, ttl_seconds = seconds, seen_version = seen });
    }
    private Task UnlockAsync() => api.DeleteAsync<JsonElement>($"api/sync/lock?client_id={Uri.EscapeDataString(config.ClientId ?? "")}");

    /// <summary>
    /// The remote server's library as the lock named it. At the first contact, or after everything there was replaced,
    /// the ids in this library mean nothing: after a backup every item counts as new, and the server links the ones it has.
    /// </summary>
    private async Task OpenLibraryAsync(JsonElement locked)
    {
        if (!_remote) return;
        _library = locked.ValueKind == JsonValueKind.Object && PeerSyncStore.Int(locked, "protocol") == ServerProtocol ? PeerSyncStore.Text(locked, "library") : "";
        if (_library.Length == 0) throw new InvalidOperationException(OldServer);
        using var scope = scopes.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
        if (await KnownLibraryAsync(db) == _library) return;
        await PeerFirstSync.BackupAsync(db);
        // Older versions stored folders by the other PC's number, so an item can be in a folder that isn't there.
        await PeerSql.Execute(db, "UPDATE Links SET ParentId=NULL WHERE ParentId IS NOT NULL AND ParentId NOT IN (SELECT Id FROM Links)");
        await PeerFirstSync.MarkItemsToSendAsync(db, startOver: true);
        await PeerSql.Execute(db, "INSERT INTO PeerSyncPairing VALUES(1,$p0)", _library);
        PeerSyncLog.Write("sync", "First sync with this library on the server.");
    }
    private static async Task<string?> KnownLibraryAsync(WinWorkDbContext db) =>
        (await PeerSql.Query(db, "SELECT InstanceId FROM PeerSyncPairing WHERE Id=1")).Select(row => (string)row[0]).FirstOrDefault();

    public async Task<SyncResult> PushAsync()
    {
        var result = new SyncResult { Success = true };
        var locked = await LockAsync(120);
        if (!locked.Success) return LockFailure(locked);
        try
        {
            await OpenLibraryAsync(locked.Data);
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
        finally { await UnlockAsync(); }
    }

    /// <summary>
    /// Replaces everything on the remote server with <paramref name="entities"/> and learns the new ids from the answer.
    /// Items here are not touched.
    /// </summary>
    public async Task<SyncResult> UploadAllAsync(Dictionary<string, List<Dictionary<string, object?>>> entities, DateTime readAt)
    {
        var locked = await LockAsync(120);
        if (!locked.Success) return LockFailure(locked);
        try
        {
            if (PeerSyncStore.Int(locked.Data, "protocol") != ServerProtocol) throw new InvalidOperationException(OldServer);
            var response = await api.PostJsonAsync("api/sync/full-import", new { protocol = Protocol, client_id = config.ClientId, entities });
            if (!response.Success) return new SyncResult { Success = false, Error = response.Error };
            using (var scope = scopes.CreateScope())
            {
                var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>(); db.SkipSyncTracking = true;
                await using var tx = await db.Database.BeginTransactionAsync();
                // Edits and deletions made while the upload ran are still to be sent.
                var since = await db.SyncTrackingEntries.AsNoTracking().Where(e => e.LocalModifiedAt >= readAt).ToListAsync();
                foreach (var table in new[] { "SyncTrackingEntries", "PeerSyncCursors", "PeerSyncPairing" }) await PeerSql.Execute(db, $"DELETE FROM {table}");
                foreach (var type in response.Data.GetProperty("ids").EnumerateObject()) foreach (var id in type.Value.EnumerateObject())
                {
                    var localId = int.Parse(id.Name, System.Globalization.CultureInfo.InvariantCulture);
                    var edited = since.FirstOrDefault(e => e.EntityType == type.Name && e.LocalId == localId);
                    db.SyncTrackingEntries.Add(new() { EntityType = type.Name, LocalId = localId, ServerId = id.Value[0].GetInt32(), ServerSyncVersion = id.Value[1].GetInt64(),
                        Status = edited == null ? SyncStatus.Synced : SyncStatus.PendingPush, PendingAction = edited?.PendingAction ?? "update",
                        LocalModifiedAt = edited?.LocalModifiedAt, IsDeleted = edited?.IsDeleted ?? false, LastPushedAt = DateTime.UtcNow });
                }
                await db.SaveChangesAsync();
                await PeerSql.Execute(db, "INSERT INTO PeerSyncPairing VALUES(1,$p0)", PeerSyncStore.Text(response.Data, "library"));
                foreach (var type in PeerSyncSchema.EntityTypes.Keys.Where(PeerEntityCodec.IsSharedType))
                    await PeerSql.Execute(db, "INSERT INTO PeerSyncCursors VALUES($p0,$p1)", type, PeerSyncStore.Long(response.Data, "version"));
                await tx.CommitAsync();
                await PeerFirstSync.MarkItemsToSendAsync(db, startOver: false); // What the server couldn't store is tried again.
            }
            var results = response.Data.GetProperty("results").EnumerateObject().ToArray();
            var failed = results.Sum(t => PeerSyncStore.Int(t.Value, "errors"));
            return new SyncResult
            {
                Success = failed == 0, PushedCount = results.Sum(t => PeerSyncStore.Int(t.Value, "created")), ErrorCount = failed,
                Error = failed == 0 ? null : $"{failed} item(s) could not be stored on the server. Everything else is there. The server's Sync page has the details.",
            };
        }
        finally { await UnlockAsync(); }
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
                var lost = false;
                if (entity != null) foreach (var (field, target, id) in PeerEntityCodec.References(db, entity).ToArray())
                {
                    // Left behind by an older remote sync. What it belonged to is gone, so nobody can show it either.
                    if (_remote && await PeerEntityCodec.Find(db, target, id) == null) { lost = true; break; }
                    var known = entries.FirstOrDefault(e => e.EntityType == target && e.LocalId == id)?.ServerId;
                    if (known > 0) refs[field] = known.Value;
                }
                if (lost) { PeerSyncLog.Write("sync", $"{entry.EntityType}#{entry.LocalId} belongs to an item that doesn't exist here; skipped."); continue; }
                var data = entity == null ? null : PeerEntityCodec.Data(db, entity);
                bytes += data == null ? 0 : JsonSerializer.SerializeToUtf8Bytes(data).Length;
                changes.Add(new { entity_type = entry.EntityType, local_id = entry.LocalId, server_id = entry.ServerId,
                    action = entry.PendingAction, client_sync_version = entry.ServerSyncVersion,
                    data, references = refs, first_sync = firstSync });
                sent[(entry.EntityType, entry.LocalId)] = entry.LocalModifiedAt;
            }
        }
        if (changes.Count == 0) return (0, 0);
        var response = await api.PostJsonAsync("api/sync/push", new { protocol = Protocol, library = _library, client_id = config.ClientId, changes });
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
            if (_remote) _library = await KnownLibraryAsync(db) ?? "";
        }
        var response = await api.PostJsonAsync("api/sync/pull", new { protocol = Protocol, library = _library, client_id = config.ClientId, last_sync_versions = cursors });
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
                if (action == "delete")
                {
                    if (entity is Link gone) // Items that were put in the folder here, meanwhile, move to the top.
                        foreach (var child in await db.Links.Where(l => l.ParentId == gone.Id).ToListAsync()) child.ParentId = null;
                    if (entity != null) db.Remove(entity);
                }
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
                    if (entity is Notification { LinkId: > 0 } note) // Not a foreign key, but still the other device's number.
                        note.LinkId = await db.SyncTrackingEntries.Where(e => e.EntityType == "link" && e.ServerId == note.LinkId).Select(e => (int?)e.LocalId).FirstOrDefaultAsync();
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
        var copy = resolution == ConflictResolution.SaveAsCopy;
        if (copy && !_remote) throw new InvalidOperationException("LAN peers support Keep Server, Keep Client, and Merge. Copy an item locally before resolving if you need both.");
        if (copy && conflict.EntityType is not ("link" or "tag" or "component_instance")) throw new InvalidOperationException("Only items, tags and component instances can be kept as a copy. Accept the server's version or this PC's.");
        var locked = await LockAsync(60);
        if (!locked.Success) throw new InvalidOperationException(locked.Error ?? "Sync is locked by another client.");
        try
        {
            if (_remote)
            {
                using var check = scopes.CreateScope();
                if (PeerSyncStore.Int(locked.Data, "protocol") != ServerProtocol) throw new InvalidOperationException(OldServer);
                _library = PeerSyncStore.Text(locked.Data, "library");
                if (await KnownLibraryAsync(check.ServiceProvider.GetRequiredService<WinWorkDbContext>()) != _library)
                    throw new InvalidOperationException("Everything on the server was replaced. Sync first, then look at the conflicts again.");
            }
            var response = await api.PostJsonAsync("api/sync/resolve-conflict", new { protocol = Protocol, library = _library, client_id = config.ClientId, entity_type = conflict.EntityType,
                entity_id = conflict.ServerId, client_sync_version = conflict.ServerSyncVersion, resolution = (copy ? ConflictResolution.KeepServer : resolution).ToString().ToLowerInvariant(), merged_data = mergedData });
            if (!response.Success) throw new InvalidOperationException(response.Error);
            using var scope = scopes.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>(); db.SkipSyncTracking = true;
            using var tx = await db.Database.BeginTransactionAsync();
            var tracking = await db.SyncTrackingEntries.SingleAsync(e => e.EntityType == conflict.EntityType && e.LocalId == conflict.LocalId);
            if (tracking.Status != SyncStatus.Conflicted || tracking.ServerSyncVersion != conflict.ServerSyncVersion)
                throw new InvalidOperationException("The local item changed during conflict resolution. Sync and review it again before replacing local data.");
            var action = PeerSyncStore.Text(response.Data, "action"); var entity = await PeerEntityCodec.Find(db, conflict.EntityType, conflict.LocalId);
            if (copy) await AddCopyAsync(db, entity ?? throw new InvalidOperationException("This PC's version is a deletion, so there is nothing to copy."));
            if (resolution != ConflictResolution.KeepClient)
            {
                if (action == "delete")
                {
                    if (entity is Link gone) foreach (var child in await db.Links.Where(l => l.ParentId == gone.Id).ToListAsync()) child.ParentId = null;
                    if (entity != null) db.Remove(entity);
                }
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
            if (resolution == ConflictResolution.KeepClient && action == "delete" && entity != null)
            {
                if (!_remote) throw new InvalidOperationException("The host deleted this item. Copy it locally and keep the server deletion before syncing the copy.");
                // Kept although another PC deleted it, so it goes to the server as a new item.
                tracking.ServerId = null; tracking.ServerSyncVersion = 0; tracking.Status = SyncStatus.NewLocal; tracking.PendingAction = "create";
            }
            tracking.ConflictServerData = null; tracking.ConflictLocalData = null; tracking.ConflictAction = null;
            await db.SaveChangesAsync(); await tx.CommitAsync();
        }
        finally { await UnlockAsync(); }
    }

    /// <summary>This PC's version as a new item, which the next sync sends.</summary>
    private static async Task AddCopyAsync(WinWorkDbContext db, object entity)
    {
        var copy = db.Entry(entity).CurrentValues.ToObject();
        PeerEntityCodec.SetId(copy, 0);
        var name = copy.GetType().GetProperty("Name")!;
        name.SetValue(copy, (string)name.GetValue(copy)! + " (copy)");
        db.SkipSyncTracking = false;
        try { db.Add(copy); await db.SaveChangesAsync(); }
        finally { db.SkipSyncTracking = true; }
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
