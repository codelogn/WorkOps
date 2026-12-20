using Microsoft.EntityFrameworkCore;

namespace WinWork.Data;

/// <summary>SQLite-owned versions capture ALL writes, including host-local edits and cascades,
/// atomically with the entity write. No EF migration or Windows dependency is required.</summary>
// Interpolated SQL below contains only the closed EntityTypes map, EF model identifiers
// (quoted/escaped), and int IDs read from this database; never network/request values.
#pragma warning disable EF1002
public static class PeerSyncSchema
{
    public static readonly IReadOnlyDictionary<string, Type> EntityTypes = new Dictionary<string, Type>
    {
        ["tag"] = typeof(WinWork.Models.Tag), ["component_type"] = typeof(WinWork.Models.ComponentType),
        ["component_instance"] = typeof(WinWork.Models.ComponentInstance), ["app"] = typeof(WinWork.Models.App),
        ["link"] = typeof(WinWork.Models.Link), ["app_settings"] = typeof(WinWork.Models.AppSettings),
        ["notification"] = typeof(WinWork.Models.Notification), ["hot_nav"] = typeof(WinWork.Models.HotNav),
        ["hot_nav_root"] = typeof(WinWork.Models.HotNavRoot), ["app_version"] = typeof(WinWork.Models.AppVersion),
        ["app_execution_log"] = typeof(WinWork.Models.AppExecutionLog), ["app_step"] = typeof(WinWork.Models.AppStep),
        ["step_connection"] = typeof(WinWork.Models.StepConnection), ["app_trigger"] = typeof(WinWork.Models.AppTrigger),
        ["instance_version"] = typeof(WinWork.Models.InstanceVersion), ["app_setting"] = typeof(WinWork.Models.AppSetting)
    };

    public static async Task EnsureAsync(WinWorkDbContext db, CancellationToken ct = default)
    {
        if (!db.Database.IsSqlite()) return;
        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS PeerSyncClock (Id INTEGER PRIMARY KEY CHECK(Id=1), Value INTEGER NOT NULL);
            INSERT OR IGNORE INTO PeerSyncClock VALUES(1,0);
            CREATE TABLE IF NOT EXISTS PeerSyncVersions (
                EntityType TEXT NOT NULL, EntityId INTEGER NOT NULL, Version INTEGER NOT NULL,
                Action TEXT NOT NULL, PRIMARY KEY(EntityType,EntityId));
            CREATE INDEX IF NOT EXISTS IX_PeerSyncVersions_Version ON PeerSyncVersions(Version);
            CREATE TABLE IF NOT EXISTS PeerSyncClientIds (
                ClientId TEXT NOT NULL, EntityType TEXT NOT NULL, LocalId INTEGER NOT NULL, ServerId INTEGER NOT NULL,
                PRIMARY KEY(ClientId,EntityType,LocalId));
            CREATE TABLE IF NOT EXISTS PeerSyncPairing (Id INTEGER PRIMARY KEY CHECK(Id=1), InstanceId TEXT NOT NULL);
            CREATE TABLE IF NOT EXISTS PeerSyncCursors (EntityType TEXT PRIMARY KEY, Version INTEGER NOT NULL);
            """, ct);
        foreach (var (name, type) in EntityTypes)
        {
            var entity = db.Model.FindEntityType(type)!;
            var table = entity.GetTableName()!.Replace("\"", "\"\"");
            // A database built by an older frozen migration may not contain every optional table.
            var connection = db.Database.GetDbConnection();
            await db.Database.OpenConnectionAsync(ct);
            using var check = connection.CreateCommand();
            check.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=$name";
            var p = check.CreateParameter(); p.ParameterName = "$name"; p.Value = entity.GetTableName()!; check.Parameters.Add(p);
            if (Convert.ToInt32(await check.ExecuteScalarAsync(ct)) == 0) continue;
            foreach (var (sqlAction, action, row) in new[] { ("INSERT", "create", "NEW"), ("UPDATE", "update", "NEW"), ("DELETE", "delete", "OLD") })
            {
                // Never replicate machine-local LAN credentials/settings, including the host key hash.
                var filter = name == "app_settings" ? $"WHEN {row}.\"Key\" NOT LIKE 'PeerSync.%'" : "";
                await db.Database.ExecuteSqlRawAsync($$"""
                    CREATE TRIGGER IF NOT EXISTS "PeerSync_{{name}}_{{sqlAction}}" AFTER {{sqlAction}} ON "{{table}}" {{filter}}
                    BEGIN
                      UPDATE PeerSyncClock SET Value=Value+1 WHERE Id=1;
                      INSERT INTO PeerSyncVersions(EntityType,EntityId,Version,Action)
                      VALUES('{{name}}',{{row}}.Id,(SELECT Value FROM PeerSyncClock WHERE Id=1),'{{action}}')
                      ON CONFLICT(EntityType,EntityId) DO UPDATE SET Version=excluded.Version,Action=excluded.Action;
                    END;
                    """, ct);
            }
            // Bootstrap pre-feature records. Trigger registration/seed is idempotent and does not
            // bump existing versions on every launch. Each seed gets its own global version.
            var condition = name == "app_settings" ? " AND \"Key\" NOT LIKE 'PeerSync.%'" : "";
            using var ids = connection.CreateCommand();
            ids.CommandText = $"SELECT Id FROM \"{table}\" WHERE Id NOT IN (SELECT EntityId FROM PeerSyncVersions WHERE EntityType='{name}'){condition}";
            var missing = new List<int>();
            using (var reader = await ids.ExecuteReaderAsync(ct)) while (await reader.ReadAsync(ct)) missing.Add(reader.GetInt32(0));
            foreach (var id in missing)
                await db.Database.ExecuteSqlRawAsync($$"""
                    UPDATE PeerSyncClock SET Value=Value+1 WHERE Id=1;
                    INSERT OR IGNORE INTO PeerSyncVersions VALUES('{{name}}',{{id}},(SELECT Value FROM PeerSyncClock WHERE Id=1),'create');
                    """, ct);
        }
    }
}
