using WinWork.Data;

namespace WinWork.Core.Tests.Data;

public class LegacyDatabaseMigrationTests
{
    [Fact]
    public void TryMigrateLegacyDatabaseFile_RenamesLegacyDbAndSidecars()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"workops_rename_{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var legacy = Path.Combine(folder, DatabaseConfiguration.LegacyDatabaseFileName);
            var target = Path.Combine(folder, DatabaseConfiguration.DefaultDatabaseFileName);
            File.WriteAllText(legacy, "db");
            File.WriteAllText(legacy + "-wal", "wal");
            File.WriteAllText(legacy + "-shm", "shm");

            DatabaseConfiguration.TryMigrateLegacyDatabaseFile(folder, target);

            Assert.False(File.Exists(legacy));
            Assert.True(File.Exists(target));
            Assert.Equal("db", File.ReadAllText(target));
            Assert.True(File.Exists(target + "-wal"));
            Assert.True(File.Exists(target + "-shm"));
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch { }
        }
    }

    [Fact]
    public void TryMigrateLegacyDatabaseFile_DoesNotOverwriteExistingTarget()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"workops_rename_{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var legacy = Path.Combine(folder, DatabaseConfiguration.LegacyDatabaseFileName);
            var target = Path.Combine(folder, DatabaseConfiguration.DefaultDatabaseFileName);
            File.WriteAllText(legacy, "old");
            File.WriteAllText(target, "current");

            DatabaseConfiguration.TryMigrateLegacyDatabaseFile(folder, target);

            // Existing workops.db wins; legacy file is left untouched.
            Assert.Equal("current", File.ReadAllText(target));
            Assert.True(File.Exists(legacy));
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch { }
        }
    }

    [Fact]
    public void TryMigrateLegacyDatabaseFile_NoLegacyFile_IsNoOp()
    {
        var folder = Path.Combine(Path.GetTempPath(), $"workops_rename_{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        try
        {
            var target = Path.Combine(folder, DatabaseConfiguration.DefaultDatabaseFileName);

            DatabaseConfiguration.TryMigrateLegacyDatabaseFile(folder, target);

            Assert.False(File.Exists(target));
        }
        finally
        {
            try { Directory.Delete(folder, recursive: true); } catch { }
        }
    }
}
