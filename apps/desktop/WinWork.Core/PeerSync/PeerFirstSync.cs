using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using WinWork.Core.Services;
using WinWork.Data;

namespace WinWork.Core.PeerSync;

/// <summary>Gets a library ready to merge with another device: a backup first, then every item marked "to send".</summary>
internal static class PeerFirstSync
{
    /// <summary>Copies the library into a Backups folder beside it. Throws when that fails: no backup, no merge.</summary>
    public static async Task<string?> BackupAsync(WinWorkDbContext db)
    {
        var path = (db.Database.GetDbConnection() as SqliteConnection)?.DataSource;
        if (string.IsNullOrEmpty(path) || !File.Exists(path)) return null; // In-memory (tests).
        var folder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "Backups");
        var backup = await DatabaseBackupService.CreateBackupAsync(path, folder)
            ?? throw new IOException("WorkOps could not back up this library, so nothing was changed. Check free disk space, then try again.");
        PeerSyncLog.Write("backup", "Library backed up before pairing: " + backup);
        return backup;
    }

    /// <summary>
    /// Items made before sync tracking existed have no tracking row and would never be sent. With
    /// <paramref name="startOver"/> the rows of an earlier, different sync partner (such as an old server) are
    /// dropped first: their ids mean nothing to the new device. The items themselves are never touched.
    /// </summary>
    public static async Task MarkItemsToSendAsync(WinWorkDbContext db, bool startOver)
    {
        await using var tx = await db.Database.BeginTransactionAsync();
        if (startOver)
        {
            await PeerSql.Execute(db, "DELETE FROM SyncTrackingEntries");
            await PeerSql.Execute(db, "DELETE FROM PeerSyncCursors");
            await PeerSql.Execute(db, "DELETE FROM PeerSyncPairing");
        }
        foreach (var (name, type) in PeerSyncSchema.EntityTypes)
        {
            if (!PeerEntityCodec.IsSharedType(name)) continue;
            var table = db.Model.FindEntityType(type)!.GetTableName()!;
            if (await PeerSql.Number(db, "SELECT COUNT(*) FROM sqlite_master WHERE type='table' AND name=$p0", table) == 0) continue;
            await PeerSql.Execute(db, $"""
                INSERT INTO SyncTrackingEntries(EntityType,LocalId,Status,ServerSyncVersion,PendingAction,IsDeleted)
                SELECT $p0,Id,4,0,'create',0 FROM "{table.Replace("\"", "\"\"")}"
                WHERE Id NOT IN (SELECT LocalId FROM SyncTrackingEntries WHERE EntityType=$p0)
                """, name);
        }
        await tx.CommitAsync();
    }
}
