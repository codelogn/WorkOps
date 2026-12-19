namespace WinWork.UI.Utils;

/// <summary>
/// Single source of truth for every folder/file WinWork reads or writes outside its own install
/// directory — used both to self-heal missing folders at startup and to show a live status list
/// in Settings (System Info &amp; Logs), so "where is my data" is answerable by looking, not
/// guessing. Reuses each path's existing canonical accessor rather than reconstructing paths
/// independently, to avoid the exact kind of drift a divergent, hand-duplicated path caused
/// elsewhere in this codebase (DatabaseMigrationService's now-dead LocalAppData-based path).
///
/// Not every location is under the same AppData root: most are Roaming (%APPDATA%\WinWork), but
/// WebView2, debug logs, and the sync/storage config are under Local
/// (%LOCALAPPDATA%\WinWork) — worth surfacing explicitly, since checking only one root would
/// genuinely miss the other.
/// </summary>
public static class AppDataLocations
{
    public sealed record LocationStatus(
        string Category,
        string Label,
        string Path,
        bool IsFolder,
        bool Exists,
        bool Optional);

    /// <summary>Pure query - no side effects. Safe to call before or after EnsureFoldersExist().</summary>
    public static IReadOnlyList<LocationStatus> GetAll()
    {
        var list = new List<LocationStatus>();

        // Database (Roaming)
        var dbPath = WinWork.Data.DatabaseConfiguration.GetDatabasePath();
        var dbFolder = System.IO.Path.GetDirectoryName(dbPath) ?? string.Empty;
        list.Add(new LocationStatus("Database", "Database folder", dbFolder, IsFolder: true,
            Exists: System.IO.Directory.Exists(dbFolder), Optional: false));
        list.Add(new LocationStatus("Database", "Database file", dbPath, IsFolder: false,
            Exists: System.IO.File.Exists(dbPath), Optional: false));

        var dbConfigPath = WinWork.Data.DatabaseConfiguration.GetDatabaseConfigPath();
        list.Add(new LocationStatus("Database", "Custom database path override", dbConfigPath, IsFolder: false,
            Exists: System.IO.File.Exists(dbConfigPath), Optional: true));

        // Backups (Documents)
        var backupFolder = WinWork.Core.Services.DatabaseBackupService.GetDefaultBackupFolder();
        list.Add(new LocationStatus("Backup", "Backups folder", backupFolder, IsFolder: true,
            Exists: System.IO.Directory.Exists(backupFolder), Optional: false));

        // Logs (Roaming startup log, Local debug log - deliberately different roots)
        list.Add(new LocationStatus("Logs", "Startup logs folder", StartupSessionLogger.LogDirectory, IsFolder: true,
            Exists: System.IO.Directory.Exists(StartupSessionLogger.LogDirectory), Optional: false));

        var debugLogsFolder = FileLogger.GetLogsDirectory();
        list.Add(new LocationStatus("Logs", "Debug logs folder", debugLogsFolder, IsFolder: true,
            Exists: System.IO.Directory.Exists(debugLogsFolder), Optional: false));

        // WebView2 (Local)
        var webView2Folder = SharedWebView2Environment.GetUserDataFolder();
        list.Add(new LocationStatus("WebView2", "WebView2 user data folder", webView2Folder, IsFolder: true,
            Exists: System.IO.Directory.Exists(webView2Folder), Optional: false));

        // Sync/storage config (Local, optional - absence just means LocalOnly mode)
        var storageConfigPath = WinWork.Core.Remote.StorageConfiguration.GetConfigFilePath();
        list.Add(new LocationStatus("Sync", "Remote/sync config", storageConfigPath, IsFolder: false,
            Exists: System.IO.File.Exists(storageConfigPath), Optional: true));

        return list;
    }

    /// <summary>
    /// Creates every known FOLDER location that doesn't exist yet. Never touches file entries
    /// (the database itself is created by the normal EF Core init path; the two optional config
    /// files are meant to be absent until the user actually configures something). Best-effort per
    /// entry - one failing folder shouldn't block the rest.
    /// </summary>
    public static void EnsureFoldersExist()
    {
        foreach (var location in GetAll().Where(l => l.IsFolder))
        {
            try
            {
                System.IO.Directory.CreateDirectory(location.Path);
            }
            catch (Exception ex)
            {
                FileLogger.Log($"AppDataLocations: failed to ensure '{location.Label}' ({location.Path}): {ex.Message}");
            }
        }
    }
}
