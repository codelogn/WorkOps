using Microsoft.Data.Sqlite;

namespace WinWork.Core.Services;

/// <summary>
/// Creates SQLite database backups using the online backup API (safe while connections are open).
/// </summary>
public static class DatabaseBackupService
{
    public const string BackupFilePrefix = "winwork_bk_";

    public static string GetDefaultBackupFolder()
    {
        return Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "WinWork",
            "Backups");
    }

    /// <summary>
    /// Creates a timestamped backup of the database at <paramref name="dbPath"/>.
    /// Returns the backup file path, or null on failure.
    /// </summary>
    public static async Task<string?> CreateBackupAsync(string dbPath, string? backupFolder = null)
    {
        if (string.IsNullOrWhiteSpace(dbPath) || !File.Exists(dbPath))
            return null;

        try
        {
            var folder = string.IsNullOrWhiteSpace(backupFolder)
                ? GetDefaultBackupFolder()
                : backupFolder.Trim();

            Directory.CreateDirectory(folder);

            var timestamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var backupPath = Path.Combine(folder, $"{BackupFilePrefix}{timestamp}.db");

            await using var source = new SqliteConnection($"Data Source={dbPath}");
            await source.OpenAsync();

            await using var destination = new SqliteConnection($"Data Source={backupPath}");
            await destination.OpenAsync();

            source.BackupDatabase(destination);

            return backupPath;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    /// Deletes backup files older than <paramref name="retentionDays"/> in the given folder.
    /// </summary>
    public static void CleanupOldBackups(string? backupFolder, int retentionDays)
    {
        if (retentionDays < 1)
            return;

        var folder = string.IsNullOrWhiteSpace(backupFolder)
            ? GetDefaultBackupFolder()
            : backupFolder.Trim();

        if (!Directory.Exists(folder))
            return;

        var cutoff = DateTime.Now.AddDays(-retentionDays);

        foreach (var file in Directory.GetFiles(folder, $"{BackupFilePrefix}*.db"))
        {
            try
            {
                if (File.GetLastWriteTime(file) < cutoff)
                    File.Delete(file);
            }
            catch
            {
                // Best-effort cleanup
            }
        }
    }
}
