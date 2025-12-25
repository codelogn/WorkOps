using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WinWork.Data;

namespace WinWork.Core.Services;

/// <summary>
/// Automatically applies database migrations on application startup.
/// Creates the database if it doesn't exist and updates schema as needed.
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
            var pendingMigrations = await context.Database.GetPendingMigrationsAsync();
            var pendingList = pendingMigrations.ToList();
            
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
            await context.Database.MigrateAsync();
            
            if (pendingList.Any())
            {
                _logger.LogInformation($"AutoMigration: Successfully applied {pendingList.Count} migration(s)");
            }
            
            // Verify database is ready
            var appliedMigrations = await context.Database.GetAppliedMigrationsAsync();
            _logger.LogInformation($"AutoMigration: Database ready with {appliedMigrations.Count()} applied migration(s)");
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "AutoMigration: FAILED to ensure database");
            
            // Write detailed error to file for debugging
            try
            {
                var appDataPath = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
                var logPath = Path.Combine(appDataPath, "WinWork", "automigration_error.log");
                var errorDetails = $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}] AutoMigration Error:\n{ex}\n\n";
                File.AppendAllText(logPath, errorDetails);
            }
            catch { /* Ignore logging errors */ }
            
            throw new InvalidOperationException($"Database migration failed. See logs for details.\n\nActual error: {ex.Message}", ex);
        }
    }
}
