using Microsoft.Data.Sqlite;
using WinWork.Core.Services;

namespace WinWork.Core.Tests.Services;

public class DatabaseBackupServiceTests : IDisposable
{
    private readonly string _tempDir;
    private readonly string _dbPath;

    public DatabaseBackupServiceTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "WinWorkBackupTests_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _dbPath = Path.Combine(_tempDir, "test.db");

        using var connection = new SqliteConnection($"Data Source={_dbPath}");
        connection.Open();
        using var cmd = connection.CreateCommand();
        cmd.CommandText = "CREATE TABLE Items (Id INTEGER PRIMARY KEY, Name TEXT NOT NULL); INSERT INTO Items (Name) VALUES ('alpha');";
        cmd.ExecuteNonQuery();
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
            // Best-effort
        }
    }

    [Fact]
    public async Task CreateBackupAsync_CreatesCopyWithData()
    {
        var backupFolder = Path.Combine(_tempDir, "backups");
        var result = await DatabaseBackupService.CreateBackupAsync(_dbPath, backupFolder);

        Assert.NotNull(result);
        Assert.True(File.Exists(result));

        await using var backupConn = new SqliteConnection($"Data Source={result}");
        await backupConn.OpenAsync();
        using var cmd = backupConn.CreateCommand();
        cmd.CommandText = "SELECT Name FROM Items LIMIT 1";
        var name = await cmd.ExecuteScalarAsync();
        Assert.Equal("alpha", name);
    }

    [Fact]
    public async Task CreateBackupAsync_MissingDb_ReturnsNull()
    {
        var result = await DatabaseBackupService.CreateBackupAsync(
            Path.Combine(_tempDir, "missing.db"),
            Path.Combine(_tempDir, "backups"));

        Assert.Null(result);
    }

    [Fact]
    public async Task CleanupOldBackups_RemovesExpiredFiles()
    {
        var backupFolder = Path.Combine(_tempDir, "retention");
        Directory.CreateDirectory(backupFolder);

        var oldFile = Path.Combine(backupFolder, $"{DatabaseBackupService.BackupFilePrefix}old.db");
        var newFile = Path.Combine(backupFolder, $"{DatabaseBackupService.BackupFilePrefix}new.db");
        await File.WriteAllTextAsync(oldFile, "old");
        await File.WriteAllTextAsync(newFile, "new");
        File.SetLastWriteTime(oldFile, DateTime.Now.AddDays(-40));

        DatabaseBackupService.CleanupOldBackups(backupFolder, 30);

        Assert.False(File.Exists(oldFile));
        Assert.True(File.Exists(newFile));
    }
}
