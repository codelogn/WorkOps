using System.Reflection;
using Microsoft.EntityFrameworkCore;
using WinWork.Core.Interfaces;
using WinWork.Data;

namespace WinWork.Core.Services;

public sealed class InstallationDiagnosticsInfo
{
    public string AppVersion { get; init; } = "";
    public string? LastLaunchedVersion { get; init; }
    public string BuildCommit { get; init; } = "";
    public string BuildDate { get; init; } = "";
    public string InstallPath { get; init; } = "";
    public string DotNetRuntime { get; init; } = "";
    public string OsDescription { get; init; } = "";

    public string DatabasePath { get; init; } = "";
    public string? DatabaseSize { get; init; }
    public string? DatabaseLastModified { get; init; }
    public int CurrentSchemaRevision { get; init; }
    public int StoredSchemaRevision { get; init; }
    public bool NeedsSchemaWork { get; init; }
    public string? IntegrityCheckResult { get; init; }

    public IReadOnlyList<string> PendingMigrations { get; init; } = Array.Empty<string>();
    public IReadOnlyList<string> AppliedMigrations { get; init; } = Array.Empty<string>();

    public string? LastBackupUtc { get; init; }
    public string? BackupFolder { get; init; }
    public string StorageMode { get; init; } = "";

    public string AppDataFolder { get; init; } = "";
    public string LocalAppDataFolder { get; init; } = "";
    public string StartupLogPath { get; init; } = "";
    public string StartupLogFolder { get; init; } = "";
    public string DbInitLogPath { get; init; } = "";
    public string DebugLogFolder { get; init; } = "";
    public string? TodayDebugLogPath { get; init; }
    public string? PublishLogPath { get; init; }
    public string? SyncTrackingLogPath { get; init; }

    public string ToReportText()
    {
        var sb = new System.Text.StringBuilder();
        sb.AppendLine("WorkOps System Diagnostics");
        sb.AppendLine($"Generated (UTC): {DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}Z");
        sb.AppendLine();
        sb.AppendLine("=== Application ===");
        sb.AppendLine($"Version: {AppVersion}");
        sb.AppendLine($"Last launched version: {LastLaunchedVersion ?? "—"}");
        sb.AppendLine($"Build commit: {BuildCommit}");
        sb.AppendLine($"Build date: {BuildDate}");
        sb.AppendLine($"Install path: {InstallPath}");
        sb.AppendLine($".NET: {DotNetRuntime}");
        sb.AppendLine($"OS: {OsDescription}");
        sb.AppendLine($"Storage mode: {StorageMode}");
        sb.AppendLine();
        sb.AppendLine("=== Database ===");
        sb.AppendLine($"Path: {DatabasePath}");
        sb.AppendLine($"Size: {DatabaseSize ?? "—"}");
        sb.AppendLine($"Last modified: {DatabaseLastModified ?? "—"}");
        sb.AppendLine($"Schema revision: {StoredSchemaRevision} → {CurrentSchemaRevision} (work pending: {NeedsSchemaWork})");
        sb.AppendLine($"Integrity check: {IntegrityCheckResult ?? "—"}");
        sb.AppendLine($"Pending EF migrations: {(PendingMigrations.Count == 0 ? "none" : string.Join(", ", PendingMigrations))}");
        sb.AppendLine($"Applied EF migrations: {(AppliedMigrations.Count == 0 ? "none" : string.Join(", ", AppliedMigrations))}");
        sb.AppendLine($"Last backup (UTC): {LastBackupUtc ?? "—"}");
        sb.AppendLine($"Backup folder: {BackupFolder ?? DatabaseBackupService.GetDefaultBackupFolder()}");
        sb.AppendLine();
        sb.AppendLine("=== Log files ===");
        sb.AppendLine($"Startup / upgrade: {StartupLogPath}");
        sb.AppendLine($"DB init: {DbInitLogPath}");
        sb.AppendLine($"Debug folder: {DebugLogFolder}");
        if (!string.IsNullOrEmpty(TodayDebugLogPath))
            sb.AppendLine($"Today's debug log: {TodayDebugLogPath}");
        if (!string.IsNullOrEmpty(PublishLogPath))
            sb.AppendLine($"Publish log: {PublishLogPath}");
        if (!string.IsNullOrEmpty(SyncTrackingLogPath))
            sb.AppendLine($"Sync tracking: {SyncTrackingLogPath}");
        sb.AppendLine();
        sb.AppendLine("=== Data folders ===");
        sb.AppendLine($"AppData: {AppDataFolder}");
        sb.AppendLine($"LocalAppData: {LocalAppDataFolder}");
        return sb.ToString();
    }
}

public interface IInstallationDiagnosticsService
{
    void InvalidateCache();
    Task<InstallationDiagnosticsInfo> GatherAsync(bool forceRefresh = false, CancellationToken cancellationToken = default);
}

public class InstallationDiagnosticsService : IInstallationDiagnosticsService
{
    private static readonly TimeSpan CacheTtl = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan IntegrityCacheTtl = TimeSpan.FromMinutes(5);
    private static InstallationDiagnosticsInfo? _cached;
    private static DateTime _cachedAtUtc;
    private static string? _cachedIntegrity;
    private static DateTime _cachedIntegrityAtUtc;

    private readonly ISettingsService _settings;
    private readonly IDbContextFactory<WinWorkDbContext> _contextFactory;
    private readonly IStorageConfiguration? _storageConfiguration;

    public InstallationDiagnosticsService(
        ISettingsService settings,
        IDbContextFactory<WinWorkDbContext> contextFactory,
        IStorageConfiguration? storageConfiguration = null)
    {
        _settings = settings;
        _contextFactory = contextFactory;
        _storageConfiguration = storageConfiguration;
    }

    public void InvalidateCache()
    {
        _cached = null;
        // Keep integrity cache — refresh is expensive and rarely changes between views.
    }

    internal static void ResetCachesForTesting()
    {
        _cached = null;
        _cachedIntegrity = null;
    }

    public async Task<InstallationDiagnosticsInfo> GatherAsync(
        bool forceRefresh = false,
        CancellationToken cancellationToken = default)
    {
        if (!forceRefresh &&
            _cached != null &&
            DateTime.UtcNow - _cachedAtUtc < CacheTtl)
        {
            return _cached;
        }

        var info = await GatherCoreAsync(allowIntegrityCache: true, cancellationToken);
        _cached = info;
        _cachedAtUtc = DateTime.UtcNow;
        return info;
    }

    private async Task<InstallationDiagnosticsInfo> GatherCoreAsync(
        bool allowIntegrityCache,
        CancellationToken cancellationToken)
    {
        var appData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "WinWork");
        var localAppData = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WinWork");
        var dbPath = DatabaseConfiguration.GetDatabasePath();
        var installPath = AppDomain.CurrentDomain.BaseDirectory;

        var storedRevisionStr = await _settings.GetSettingAsync("App.SchemaRevision");
        _ = int.TryParse(storedRevisionStr, out var storedRevision);

        var pending = new List<string>();
        var applied = new List<string>();
        string? integrity = null;

        if (File.Exists(dbPath))
        {
            try
            {
                await using var context = await _contextFactory.CreateDbContextAsync(cancellationToken);
                pending.AddRange(await context.Database.GetPendingMigrationsAsync(cancellationToken));
                applied.AddRange(await context.Database.GetAppliedMigrationsAsync(cancellationToken));
            }
            catch
            {
                // Best-effort
            }

            try
            {
                integrity = await GetIntegrityCheckAsync(dbPath, allowIntegrityCache);
            }
            catch
            {
                integrity = "unavailable";
            }
        }

        var revisionChanged = storedRevision < DatabaseConfiguration.SchemaRevision;
        var needsSchemaWork = File.Exists(dbPath) && (pending.Count > 0 || revisionChanged);

        var publishLog = Path.Combine(installPath, "publish.log");
        var debugFolder = Path.Combine(localAppData, "logs", "debug");
        if (!Directory.Exists(debugFolder))
            debugFolder = Path.Combine(installPath, "logs", "debug");

        var todayLog = Path.Combine(debugFolder, $"debug_{DateTime.Now:yyyyMMdd}.log");

        string? dbSize = null;
        string? dbModified = null;
        if (File.Exists(dbPath))
        {
            var fi = new FileInfo(dbPath);
            dbSize = fi.Length < 1024 * 1024
                ? $"{fi.Length / 1024.0:F1} KB"
                : $"{fi.Length / (1024.0 * 1024.0):F1} MB";
            dbModified = fi.LastWriteTime.ToString("g");
        }

        var entry = Assembly.GetEntryAssembly() ?? Assembly.GetExecutingAssembly();

        return new InstallationDiagnosticsInfo
        {
            AppVersion = entry.GetName().Version?.ToString(3) ?? "unknown",
            LastLaunchedVersion = await _settings.GetSettingAsync("App.LastLaunchedVersion"),
            BuildCommit = GetMetadata(entry, "GitCommitHash"),
            BuildDate = GetMetadata(entry, "BuildDate"),
            InstallPath = installPath,
            DotNetRuntime = System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription,
            OsDescription = System.Runtime.InteropServices.RuntimeInformation.OSDescription,
            DatabasePath = dbPath,
            DatabaseSize = dbSize,
            DatabaseLastModified = dbModified,
            CurrentSchemaRevision = DatabaseConfiguration.SchemaRevision,
            StoredSchemaRevision = storedRevision,
            NeedsSchemaWork = needsSchemaWork,
            IntegrityCheckResult = integrity,
            PendingMigrations = pending,
            AppliedMigrations = applied,
            LastBackupUtc = await _settings.GetSettingAsync("LastBackupUtc"),
            BackupFolder = await _settings.GetSettingAsync("BackupFolder"),
            StorageMode = _storageConfiguration?.CurrentMode.ToString() ?? StorageMode.LocalOnly.ToString(),
            AppDataFolder = appData,
            LocalAppDataFolder = localAppData,
            StartupLogPath = Path.Combine(appData, "logs", "startup", "latest.log"),
            StartupLogFolder = Path.Combine(appData, "logs", "startup"),
            DbInitLogPath = Path.Combine(appData, "winwork_db_init.log"),
            DebugLogFolder = debugFolder,
            TodayDebugLogPath = File.Exists(todayLog) ? todayLog : null,
            PublishLogPath = File.Exists(publishLog) ? publishLog : null,
            SyncTrackingLogPath = Path.Combine(appData, "sync_tracking_debug.log")
        };
    }

    private static async Task<string?> GetIntegrityCheckAsync(string dbPath, bool allowCache)
    {
        if (allowCache &&
            _cachedIntegrity != null &&
            DateTime.UtcNow - _cachedIntegrityAtUtc < IntegrityCacheTtl)
        {
            return _cachedIntegrity;
        }

        var result = await DatabaseConfiguration.RunIntegrityCheckAsync(dbPath);
        _cachedIntegrity = result;
        _cachedIntegrityAtUtc = DateTime.UtcNow;
        return result;
    }

    private static string GetMetadata(Assembly assembly, string key)
    {
        return assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == key)?.Value ?? "unknown";
    }
}
