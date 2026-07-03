using WinWork.Core.Services;
using WinWork.Data;

namespace WinWork.UI.Utils;

/// <summary>
/// UI-facing wrapper for database backups using configured paths.
/// </summary>
public static class BackupHelper
{
    public static async Task<string?> CreateBackupAsync(string? backupFolder = null)
    {
        var dbPath = DatabaseConfiguration.GetDatabasePath();
        return await DatabaseBackupService.CreateBackupAsync(dbPath, backupFolder);
    }

    public static void CleanupOldBackups(int retentionDays, string? backupFolder = null)
    {
        DatabaseBackupService.CleanupOldBackups(backupFolder, retentionDays);
    }
}
