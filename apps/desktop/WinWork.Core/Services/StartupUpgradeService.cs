using System.Diagnostics;
using System.Reflection;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WinWork.Data;

namespace WinWork.Core.Services;

public enum BackupGateChoice
{
    BackupAndContinue,
    ContinueWithoutBackup,
    Cancel
}

/// <summary>
/// Result of startup upgrade preflight checks.
/// </summary>
public sealed class StartupPreflightResult
{
    public string CurrentVersion { get; init; } = "";
    public string? PreviousVersion { get; init; }
    public bool IsVersionUpgrade { get; init; }
    public bool DatabaseExists { get; init; }
    public bool NeedsSchemaWork { get; init; }
    public bool IntegrityOk { get; init; } = true;
    public string? IntegrityMessage { get; init; }
    public IReadOnlyList<string> PendingEfMigrations { get; init; } = Array.Empty<string>();
    public int CurrentSchemaRevision { get; init; }
    public int StoredSchemaRevision { get; init; }
}

/// <summary>
/// Result of applying startup migrations and schema updates.
/// </summary>
public sealed class StartupUpgradeResult
{
    public bool Success { get; init; }
    public bool Cancelled { get; init; }
    public string? BackupPath { get; init; }
    public string? ErrorMessage { get; init; }
    public SchemaUpdateResult? SchemaUpdateResult { get; init; }
    public IReadOnlyList<string> AppliedEfMigrations { get; init; } = Array.Empty<string>();
    public string DatabaseInitPath { get; init; } = "full";
    public long DatabaseInitElapsedMs { get; init; }
}

public interface IStartupUpgradeService
{
    Task<StartupPreflightResult> RunPreflightAsync(WinWorkDbContext context, ISettingsService settings);
    Task<StartupUpgradeResult> ApplyUpgradeAsync(
        WinWorkDbContext context,
        ISettingsService settings,
        BackupGateChoice backupChoice,
        string? backupPath,
        CancellationToken cancellationToken = default);
}

public class StartupUpgradeService : IStartupUpgradeService
{
    private readonly ILogger<StartupUpgradeService> _logger;

    public StartupUpgradeService(ILogger<StartupUpgradeService> logger)
    {
        _logger = logger;
    }

    public static string GetCurrentAppVersion()
    {
        var entry = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();
        return entry.GetName().Version?.ToString(3) ?? "0.0.0";
    }

    public async Task<StartupPreflightResult> RunPreflightAsync(WinWorkDbContext context, ISettingsService settings)
    {
        var dbPath = GetDatabasePathFromContext(context);
        var dbExists = File.Exists(dbPath);
        // The db file can exist without any tables (SQLite auto-creates the file on first
        // connection). Base schema decisions on whether the core schema actually exists.
        var schemaReady = dbExists && await DatabaseConfiguration.AppSettingsTableExistsAsync(context);
        var currentVersion = GetCurrentAppVersion();
        var previousVersion = await settings.GetSettingAsync("App.LastLaunchedVersion");
        var storedRevisionStr = await settings.GetSettingAsync("App.SchemaRevision");
        _ = int.TryParse(storedRevisionStr, out var storedRevision);

        var pending = new List<string>();
        if (dbExists)
        {
            try
            {
                pending.AddRange(await context.Database.GetPendingMigrationsAsync());
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "Could not enumerate pending EF migrations");
            }
        }

        var revisionChanged = storedRevision < DatabaseConfiguration.SchemaRevision;
        // Fresh install (no schema yet) always needs full schema creation.
        var needsSchemaWork = !schemaReady || pending.Count > 0 || revisionChanged;

        string? integrityMessage = null;
        var integrityOk = true;
        if (dbExists && schemaReady && needsSchemaWork)
        {
            integrityMessage = await DatabaseConfiguration.RunIntegrityCheckAsync(dbPath);
            integrityOk = string.Equals(integrityMessage, "ok", StringComparison.OrdinalIgnoreCase);
        }

        return new StartupPreflightResult
        {
            CurrentVersion = currentVersion,
            PreviousVersion = previousVersion,
            IsVersionUpgrade = !string.IsNullOrEmpty(previousVersion) &&
                               !string.Equals(previousVersion, currentVersion, StringComparison.OrdinalIgnoreCase),
            DatabaseExists = dbExists,
            NeedsSchemaWork = needsSchemaWork,
            IntegrityOk = integrityOk,
            IntegrityMessage = integrityMessage,
            PendingEfMigrations = pending,
            CurrentSchemaRevision = DatabaseConfiguration.SchemaRevision,
            StoredSchemaRevision = storedRevision
        };
    }

    public async Task<StartupUpgradeResult> ApplyUpgradeAsync(
        WinWorkDbContext context,
        ISettingsService settings,
        BackupGateChoice backupChoice,
        string? backupPath,
        CancellationToken cancellationToken = default)
    {
        if (backupChoice == BackupGateChoice.Cancel)
        {
            return new StartupUpgradeResult { Cancelled = true, Success = false };
        }

        var dbPath = GetDatabasePathFromContext(context);

        try
        {
            var storedRevisionStr = await settings.GetSettingAsync("App.SchemaRevision");
            _ = int.TryParse(storedRevisionStr, out var storedRevision);

            var dbExists = File.Exists(dbPath);
            var schemaReady = dbExists && await DatabaseConfiguration.AppSettingsTableExistsAsync(context);

            var pending = new List<string>();
            if (dbExists)
            {
                try
                {
                    pending.AddRange(await context.Database.GetPendingMigrationsAsync(cancellationToken));
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(ex, "Could not enumerate pending migrations during upgrade apply");
                }
            }

            // Fresh install (no schema yet) must run the full path so tables get created.
            var needsSchemaWork = !schemaReady ||
                pending.Count > 0 || storedRevision < DatabaseConfiguration.SchemaRevision;
            var initOptions = needsSchemaWork ? DatabaseInitOptions.Full : DatabaseInitOptions.FastPath;
            var initPath = needsSchemaWork ? "full" : "fast";
            var sw = Stopwatch.StartNew();

            if (dbExists && schemaReady && needsSchemaWork)
            {
                await DatabaseConfiguration.EnableWalModeAsync(dbPath);
            }

            var schemaResult = await DatabaseConfiguration.InitializeDatabaseAsync(context, initOptions);
            sw.Stop();

            _logger.LogInformation(
                "Startup DB init completed ({InitPath} path) in {ElapsedMs}ms",
                initPath, sw.ElapsedMilliseconds);

            if (!schemaResult.HasFailures)
            {
                await settings.SetSettingAsync("App.LastLaunchedVersion", GetCurrentAppVersion());
                await settings.SetSettingAsync("App.SchemaRevision", DatabaseConfiguration.SchemaRevision);
            }
            else
            {
                _logger.LogWarning(
                    "Schema update had failures; App.SchemaRevision not advanced (stored={Stored}, target={Target})",
                    storedRevision, DatabaseConfiguration.SchemaRevision);
            }

            return new StartupUpgradeResult
            {
                Success = !schemaResult.HasFailures,
                BackupPath = backupPath,
                SchemaUpdateResult = schemaResult,
                DatabaseInitPath = initPath,
                DatabaseInitElapsedMs = sw.ElapsedMilliseconds,
                ErrorMessage = schemaResult.HasFailures
                    ? "One or more schema update steps failed. See startup log for details."
                    : null
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Startup upgrade failed");
            return new StartupUpgradeResult
            {
                Success = false,
                BackupPath = backupPath,
                ErrorMessage = ex.Message
            };
        }
    }

    private static string GetDatabasePathFromContext(WinWorkDbContext context)
    {
        var connectionString = context.Database.GetDbConnection().ConnectionString;
        var builder = new SqliteConnectionStringBuilder(connectionString);
        return Path.GetFullPath(builder.DataSource);
    }
}
