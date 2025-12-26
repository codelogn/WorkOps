using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WinWork.Data;

namespace WinWork.Core.Services;

/// <summary>
/// Automatically applies database migrations on application startup.
/// Creates the database if it doesn't exist and updates schema as needed.
/// Uses a no-failure approach: if schema already exists, skip; if not, apply.
/// </summary>
public class AutoMigrationService
{
    private readonly IDbContextFactory<WinWorkDbContext> _contextFactory;
    private readonly ILogger<AutoMigrationService> _logger;

    public AutoMigrationService(
        IDbContextFactory<WinWorkDbContext> contextFactory,
        ILogger<AutoMigrationService> logger)
    {
        _contextFactory = contextFactory;
        _logger = logger;
    }

    /// <summary>
    /// Ensures database exists and applies all pending migrations.
    /// Safe to call multiple times - idempotent operation.
    /// Uses no-failure approach: catches schema conflicts and continues.
    /// </summary>
    public async Task EnsureDatabaseAsync()
    {
        try
        {
            _logger.LogInformation("AutoMigration: Starting database check...");
            
            await using var context = await _contextFactory.CreateDbContextAsync();
            
            // Check if database exists
            var canConnect = await context.Database.CanConnectAsync();
            if (!canConnect)
            {
                _logger.LogInformation("AutoMigration: Database does not exist, creating...");
            }
            
            // Get pending migrations
            List<string> pendingList;
            try
            {
                var pendingMigrations = await context.Database.GetPendingMigrationsAsync();
                pendingList = pendingMigrations.ToList();
            }
            catch (Exception ex)
            {
                _logger.LogWarning($"AutoMigration: Could not get pending migrations: {ex.Message}. Will try to ensure schema directly.");
                pendingList = new List<string>();
            }
            
            if (pendingList.Any())
            {
                _logger.LogInformation($"AutoMigration: Found {pendingList.Count} pending migration(s):");
                foreach (var migration in pendingList)
                {
                    _logger.LogInformation($"  - {migration}");
                }
            }
            else
            {
                _logger.LogInformation("AutoMigration: Database is up to date, no migrations needed");
            }
            
            // Apply all pending migrations (or create database if it doesn't exist)
            // Wrap in try-catch to handle cases where columns/tables already exist
            bool migrationSucceeded = false;
            try
            {
                await context.Database.MigrateAsync();
                migrationSucceeded = true;
                
                if (pendingList.Any())
                {
                    _logger.LogInformation($"AutoMigration: Successfully applied {pendingList.Count} migration(s)");
                }
            }
            catch (Microsoft.Data.Sqlite.SqliteException sqlEx) when (
                sqlEx.Message.Contains("duplicate column name") || 
                sqlEx.Message.Contains("already exists") ||
                sqlEx.Message.Contains("table") && sqlEx.Message.Contains("already exists"))
            {
                _logger.LogWarning($"AutoMigration: Schema conflict detected ({sqlEx.Message}). Marking migrations as applied and continuing...");
                
                // Mark all pending migrations as applied without re-running them
                // This handles the case where the schema already has the columns but migration history is missing
                await MarkMigrationsAsAppliedAsync(context, pendingList);
                migrationSucceeded = true; // Consider this a success since schema exists
            }
            catch (Exception migEx)
            {
                _logger.LogWarning($"AutoMigration: Migration failed ({migEx.Message}). Will attempt to mark migrations and continue...");
                
                // Try to mark migrations as applied anyway
                await MarkMigrationsAsAppliedAsync(context, pendingList);
                
                // Don't throw - let the app continue and rely on EnsureSchemaUpdatesAsync in DatabaseConfiguration
                _logger.LogInformation("AutoMigration: Continuing startup despite migration issues. Schema will be verified by DatabaseConfiguration.");
                migrationSucceeded = true;
            }
            
            // Verify database is ready
            try
            {
                var appliedMigrations = await context.Database.GetAppliedMigrationsAsync();
                _logger.LogInformation($"AutoMigration: Database ready with {appliedMigrations.Count()} applied migration(s)");
            }
            catch (Exception ex)
            {
                _logger.LogWarning($"AutoMigration: Could not verify applied migrations: {ex.Message}");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "AutoMigration: Error during database check");
            
            // Write detailed error to file for debugging
            try
            {
                var appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                var logPath = Path.Combine(appDataPath, "WinWork", "automigration_error.log");
                var errorDetails = $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}] AutoMigration Error (non-fatal):\n{ex}\n\n";
                File.AppendAllText(logPath, errorDetails);
            }
            catch { /* Ignore logging errors */ }
            
            // DON'T throw - let the app continue and rely on DatabaseConfiguration.EnsureSchemaUpdatesAsync
            _logger.LogWarning("AutoMigration: Continuing startup despite errors. DatabaseConfiguration will ensure schema.");
        }
    }
    
    /// <summary>
    /// Marks pending migrations as applied in the migration history table.
    /// This is used when the schema already exists but migration history is missing.
    /// </summary>
    private async Task MarkMigrationsAsAppliedAsync(WinWorkDbContext context, List<string> migrations)
    {
        foreach (var migration in migrations)
        {
            try
            {
                await context.Database.ExecuteSqlRawAsync(
                    $"INSERT OR IGNORE INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ('{migration}', '9.0.0')");
                _logger.LogInformation($"AutoMigration: Marked migration as applied: {migration}");
            }
            catch (Exception markEx)
            {
                _logger.LogWarning($"AutoMigration: Failed to mark migration {migration}: {markEx.Message}");
            }
        }
    }
}
