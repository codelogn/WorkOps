using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
namespace WinWork.UI.Utils
{
    public static class BackupHelper
    {
        /// <summary>
        /// Create a copy of the application's SQLite DB into the backup folder and record the last backup time via settingsService.
        /// Returns the destination file path on success, or null on failure.
        /// </summary>
        public static async Task<string?> CreateBackupAsync(string? explicitFolder = null)
        {
            try
            {
                // Determine backup folder: priority - explicit param, saved setting, default Documents\WinWork\Backups
                string backupFolder = string.Empty;
                if (!string.IsNullOrWhiteSpace(explicitFolder))
                {
                    backupFolder = explicitFolder!;
                }

                if (string.IsNullOrWhiteSpace(backupFolder))
                {
                    backupFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WinWork", "Backups");
                }

                if (!Directory.Exists(backupFolder))
                {
                    Directory.CreateDirectory(backupFolder);
                }

                // Locate current DB using configured path (supports custom database.config)
                var dbPath = WinWork.Data.DatabaseConfiguration.GetDatabasePath();
                if (!File.Exists(dbPath))
                {
                    FileLogger.Log($"Backup skipped: database file not found at {dbPath}", Microsoft.Extensions.Logging.LogLevel.Warning);
                    return null;
                }

                var timestamp = DateTime.UtcNow.ToString("yyyyMMdd_HHmmss");
                var destFile = Path.Combine(backupFolder, $"winwork_backup_{timestamp}.db");

                File.Copy(dbPath, destFile, overwrite: true);

                // Caller is responsible for recording LastBackupUtc in settings if desired

                return destFile;
            }
            catch (Exception ex)
            {
                FileLogger.Log($"Backup failed: {ex.Message}", Microsoft.Extensions.Logging.LogLevel.Error);
                return null;
            }
        }

        /// <summary>
        /// Delete backup files older than the specified retention period.
        /// </summary>
        public static void CleanupOldBackups(int retentionDays, string? explicitFolder = null)
        {
            try
            {
                var backupFolder = explicitFolder;
                if (string.IsNullOrWhiteSpace(backupFolder))
                {
                    backupFolder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "WinWork", "Backups");
                }

                if (!Directory.Exists(backupFolder))
                    return;

                var cutoff = DateTime.UtcNow.AddDays(-Math.Max(1, retentionDays));
                var backupFiles = Directory.GetFiles(backupFolder, "winwork_backup_*.db")
                    .Select(f => new FileInfo(f))
                    .Where(fi => fi.CreationTimeUtc < cutoff)
                    .ToList();

                foreach (var file in backupFiles)
                {
                    try
                    {
                        file.Delete();
                        FileLogger.Log($"Deleted old backup: {file.Name}");
                    }
                    catch (Exception ex)
                    {
                        FileLogger.Log($"Failed to delete old backup {file.Name}: {ex.Message}", Microsoft.Extensions.Logging.LogLevel.Warning);
                    }
                }

                if (backupFiles.Count > 0)
                    FileLogger.Log($"Backup cleanup: removed {backupFiles.Count} file(s) older than {retentionDays} days");
            }
            catch (Exception ex)
            {
                FileLogger.Log($"Backup cleanup failed: {ex.Message}", Microsoft.Extensions.Logging.LogLevel.Error);
            }
        }
    }
}
