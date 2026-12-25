using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using WinWork.Data;

namespace WinWork.Core.PeerSync;

/// <summary>Flask-compatible sync data contract over a local SQLite source of truth.
/// Each push is an atomic transaction; SQLite triggers version host edits as well as peer edits.</summary>
public sealed class PeerSyncStore(IServiceScopeFactory scopes)
{
    public async Task EnsureAsync()
    {
        using var scope = scopes.CreateScope();
        await PeerSyncSchema.EnsureAsync(scope.ServiceProvider.GetRequiredService<WinWorkDbContext>());
    }
    public async Task<object> PushAsync(JsonElement request)
    {
        var client = Client(request);
        var results = new List<object>();
        if (!request.TryGetProperty("changes", out var changes) || changes.ValueKind != JsonValueKind.Array || changes.GetArrayLength() > 1000)
            throw new ArgumentException("Push requires at most 1000 changes.");
        // Dependency order is supplied by the client; mappings created earlier in a batch
        // are available to child entities. Each result commits independently like Flask.
        foreach (var change in changes.EnumerateArray())
        {
            var type = Text(change, "entity_type"); var localId = Int(change, "local_id");
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
                db.SkipSyncTracking = true;
                using var tx = await db.Database.BeginTransactionAsync();
                var action = Text(change, "action");
                if (localId <= 0 || action is not ("create" or "update" or "delete")) throw new ArgumentException("Invalid entity identity or action.");
                _ = PeerEntityCodec.TypeFor(type);
                var id = Int(change, "server_id");
                if (id == 0) id = (int)await PeerSql.Number(db, "SELECT ServerId FROM PeerSyncClientIds WHERE ClientId=$p0 AND EntityType=$p1 AND LocalId=$p2", client, type, localId);
                var version = id > 0 ? await Version(db, type, id) : 0;
                // Unique seeded names/keys can already exist under another device's ID.
                // Return an explicit conflict rather than overwrite or duplicate them.
                if (id == 0 && action != "delete")
                {
                    var same = await PeerEntityCodec.FindUnique(db, type, change.GetProperty("data"));
                    if (same != null)
                    {
                        id = PeerEntityCodec.Id(same); version = await Version(db, type, id);
                        if (version > 0 && PeerEntityCodec.CanAdopt(db, type, same, change.GetProperty("data")))
                        {
                            // Same item on both devices: link the two, change neither.
                            await PeerSql.Execute(db, "INSERT INTO PeerSyncClientIds VALUES($p0,$p1,$p2,$p3) ON CONFLICT(ClientId,EntityType,LocalId) DO UPDATE SET ServerId=excluded.ServerId", client, type, localId, id);
                            await tx.CommitAsync();
                            results.Add(new { entity_type = type, local_id = localId, server_id = id, status = "applied", server_sync_version = version });
                            continue;
                        }
                    }
                }
                var expected = Long(change, "client_sync_version");
                var entity = id > 0 ? await PeerEntityCodec.Find(db, type, id) : null;
                if (entity != null && !PeerEntityCodec.IsShared(entity)) throw new ArgumentException("Machine-local settings are not shared.");
                // An acknowledged server identity never silently turns into a new entity.
                if ((version > 0 && expected != version) || (id > 0 && version == 0))
                {
                    results.Add(new { entity_type = type, local_id = localId, server_id = id, status = "conflict", server_sync_version = version,
                        conflict_action = entity == null ? "delete" : "update", conflict_data = entity == null ? null : PeerEntityCodec.Data(db, entity) });
                    continue;
                }
                if (action == "delete")
                {
                    if (entity != null) { if (!PeerEntityCodec.IsShared(entity)) throw new ArgumentException("Machine-local settings are not shared."); db.Remove(entity); }
                    else if (id == 0) { results.Add(new { entity_type = type, local_id = localId, server_id = 0, status = "applied", server_sync_version = 0 }); continue; }
                }
                else
                {
                    if (id > 0 && entity == null) throw new ArgumentException("The host entity was deleted; resolve the deletion conflict.");
                    entity ??= Activator.CreateInstance(PeerEntityCodec.TypeFor(type))!;
                    PeerEntityCodec.Apply(db, entity, change.GetProperty("data"));
                    // Explicit known server FK IDs win; remaining IDs are newly created local
                    // parents in this batch, resolved through durable per-client mappings.
                    foreach (var (field, target, sourceId) in PeerEntityCodec.References(db, entity).ToArray())
                    {
                        int targetId = 0;
                        if (change.TryGetProperty("references", out var refs) && refs.TryGetProperty(field, out var known)) targetId = known.GetInt32();
                        if (targetId == 0) targetId = (int)await PeerSql.Number(db, "SELECT ServerId FROM PeerSyncClientIds WHERE ClientId=$p0 AND EntityType=$p1 AND LocalId=$p2", client, target, sourceId);
                        if (targetId == 0 || await PeerEntityCodec.Find(db, target, targetId) == null) throw new ArgumentException($"Sync parent {target} before child {type}.");
                        PeerEntityCodec.SetReference(db, entity, field, targetId);
                    }
                    if (id == 0 && change.TryGetProperty("first_sync", out var first) && first.ValueKind == JsonValueKind.True)
                    {
                        var linked = (await PeerSql.Query(db, "SELECT ServerId FROM PeerSyncClientIds WHERE ClientId=$p0 AND EntityType=$p1", client, type)).Select(r => Convert.ToInt32(r[0])).ToHashSet();
                        if (await PeerEntityCodec.FindTwin(db, entity, linked) is { } twin)
                        {
                            id = PeerEntityCodec.Id(twin); version = await Version(db, type, id);
                            if (version > 0)
                            {
                                await PeerSql.Execute(db, "INSERT INTO PeerSyncClientIds VALUES($p0,$p1,$p2,$p3) ON CONFLICT(ClientId,EntityType,LocalId) DO UPDATE SET ServerId=excluded.ServerId", client, type, localId, id);
                                await tx.CommitAsync();
                                results.Add(new { entity_type = type, local_id = localId, server_id = id, status = "applied", server_sync_version = version });
                                continue;
                            }
                            id = 0;
                        }
                    }
                    if (id == 0) db.Add(entity);
                }
                await db.SaveChangesAsync();
                if (entity != null && id == 0) id = PeerEntityCodec.Id(entity);
                await PeerSql.Execute(db, "INSERT INTO PeerSyncClientIds VALUES($p0,$p1,$p2,$p3) ON CONFLICT(ClientId,EntityType,LocalId) DO UPDATE SET ServerId=excluded.ServerId", client, type, localId, id);
                version = await Version(db, type, id);
                await tx.CommitAsync();
                results.Add(new { entity_type = type, local_id = localId, server_id = id, status = "applied", server_sync_version = version });
            }
            catch (Exception ex) when (ex is ArgumentException or JsonException or InvalidOperationException or DbUpdateException or Microsoft.Data.Sqlite.SqliteException)
            {
                // Never return SQL, filesystem paths, or entity content in an error response.
                results.Add(new { entity_type = type, local_id = localId, status = "error", error = ex is ArgumentException ? ex.Message : "Entity could not be saved; check required fields, parent mappings, and unique names." });
            }
        }
        return new { results };
    }
    public async Task<object> PullAsync(JsonElement request)
    {
        _ = Client(request);
        using var scope = scopes.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
        // Snapshot data and its version together; concurrent desktop writes cannot make a
        // cursor advance past data not represented in this response.
        using var tx = await db.Database.BeginTransactionAsync();
        var changes = new Dictionary<string, List<object>>();
        var versions = new Dictionary<string, long>();
        foreach (var type in PeerSyncSchema.EntityTypes.Keys.Where(PeerEntityCodec.IsSharedType))
        {
            long since = request.TryGetProperty("last_sync_versions", out var last) ? Long(last, type) : 0;
            var rows = await PeerSql.Query(db, "SELECT EntityId,Version,Action FROM PeerSyncVersions WHERE EntityType=$p0 AND Version>$p1 ORDER BY Version", type, since);
            var list = new List<object>();
            foreach (var row in rows)
            {
                int id = Convert.ToInt32(row[0]); long version = Convert.ToInt64(row[1]);
                var entity = await PeerEntityCodec.Find(db, type, id);
                if (entity != null && !PeerEntityCodec.IsShared(entity)) continue;
                list.Add(new { server_id = id, local_id = id, action = entity == null ? "delete" : "update", sync_version = version,
                    data = entity == null ? null : PeerEntityCodec.Data(db, entity) });
            }
            changes[type] = list;
            versions[type] = await PeerSql.Number(db, "SELECT COALESCE(MAX(Version),0) FROM PeerSyncVersions WHERE EntityType=$p0", type);
        }
        await tx.CommitAsync();
        return new { changes, current_versions = versions };
    }
    public async Task<object> StatusAsync()
    {
        using var scope = scopes.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>();
        var status = new Dictionary<string, object>();
        foreach (var type in PeerSyncSchema.EntityTypes.Keys)
            status[type] = new { max_sync_version = await PeerSql.Number(db, "SELECT COALESCE(MAX(Version),0) FROM PeerSyncVersions WHERE EntityType=$p0", type),
                total_sync_records = await PeerSql.Number(db, "SELECT COUNT(*) FROM PeerSyncVersions WHERE EntityType=$p0", type) };
        return new { sync_status = status };
    }
    public async Task<object> ResolveAsync(JsonElement request)
    {
        var type = Text(request, "entity_type"); var id = Int(request, "entity_id");
        using var scope = scopes.CreateScope(); var db = scope.ServiceProvider.GetRequiredService<WinWorkDbContext>(); db.SkipSyncTracking = true;
        using var tx = await db.Database.BeginTransactionAsync();
        var entity = await PeerEntityCodec.Find(db, type, id);
        if (entity != null && !PeerEntityCodec.IsShared(entity)) throw new ArgumentException("Machine-local settings are not shared.");
        var version = await Version(db, type, id);
        if (request.TryGetProperty("client_sync_version", out var expected) && expected.GetInt64() != version)
            throw new ArgumentException("The host changed again. Sync and review the latest conflict before resolving.");
        var resolution = Text(request, "resolution");
        if (resolution == "merge")
        {
            if (entity == null) throw new ArgumentException("Cannot merge a deleted entity.");
            PeerEntityCodec.Apply(db, entity, request.GetProperty("merged_data"));
            await db.SaveChangesAsync(); version = await Version(db, type, id);
        }
        else if (resolution is not ("keepserver" or "keepclient")) throw new ArgumentException("Unsupported peer conflict resolution.");
        await tx.CommitAsync();
        return new { sync_version = version, action = entity == null ? "delete" : "update", data = entity == null ? null : PeerEntityCodec.Data(db, entity) };
    }
    internal static Task<long> Version(WinWorkDbContext db, string type, int id) => PeerSql.Number(db, "SELECT Version FROM PeerSyncVersions WHERE EntityType=$p0 AND EntityId=$p1", type, id);
    internal static string Text(JsonElement data, string key) => data.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString()! : "";
    internal static int Int(JsonElement data, string key) => checked((int)Long(data, key));
    internal static long Long(JsonElement data, string key) => data.TryGetProperty(key, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetInt64() : 0;
    internal static string Client(JsonElement data)
    {
        var id = Text(data, "client_id");
        if (id.Length is < 1 or > 100) throw new ArgumentException("client_id is required (maximum 100 characters).");
        return id;
    }
}
