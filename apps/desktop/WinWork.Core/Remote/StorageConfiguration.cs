using System.Text.Json;
using Microsoft.Extensions.Logging;
using WinWork.Core.Interfaces;
using WinWork.Core.Utils;

namespace WinWork.Core.Remote;

/// <summary>
/// Manages storage mode configuration.
/// Uses a local JSON file (not SQLite) to avoid circular dependency —
/// we need to know the storage mode BEFORE deciding whether to use SQLite or API.
/// </summary>
public class StorageConfiguration : IStorageConfiguration
{
    private readonly ILogger<StorageConfiguration> _logger;
    private StorageConfigData _config;
    private readonly string _configFilePath;

    /// <summary>Shared JSON options so serialization and deserialization use the same camelCase policy.</summary>
    private static readonly JsonSerializerOptions s_jsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public StorageConfiguration(ILogger<StorageConfiguration> logger)
    {
        _logger = logger;
        _configFilePath = GetConfigFilePath();
        _config = LoadConfig();

        // Same Free-edition guard as GetStartupStorageMode() below — keeps this instance's
        // CurrentMode (read by e.g. InstallationDiagnosticsService, visible on Free's System Info
        // page) truthful even though CreateHost() already forces the LocalOnly DI-registration
        // branch for Free. In-memory only — never rewrites a Pro user's saved config to disk.
        if (FeatureGateResolver.DetermineCurrentEdition() == FeatureEdition.Free)
            _config.Mode = StorageMode.LocalOnly;
    }

    public bool UsePeerSync => _config.UsePeerSync;
    public string? PeerFingerprint => _config.PeerFingerprint;
    public string? PeerInstanceId => _config.PeerInstanceId;
    public StorageMode CurrentMode => _config.Mode;
    public async Task SetPeerConfigAsync(string baseUrl, string fingerprint, string instanceId)
    {
        if (!Uri.TryCreate(baseUrl, UriKind.Absolute, out var uri) || uri.Scheme != "https" || !string.IsNullOrEmpty(uri.UserInfo))
            throw new ArgumentException("LAN sync requires an HTTPS host URL.");
        _config.ApiBaseUrl = baseUrl.TrimEnd('/');
        _config.ApiUsername = null; _config.ApiPassword = null;
        _config.PeerFingerprint = fingerprint; _config.PeerInstanceId = instanceId;
        _config.UsePeerSync = true;
        _config.ClientId ??= Guid.NewGuid().ToString("N");
        _config.Mode = StorageMode.LocalWithSync;
        await SaveConfigAsync();
    }
    public async Task ClearPeerConfigAsync()
    {
        if (!_config.UsePeerSync) return;
        _config.UsePeerSync = false;
        _config.ApiBaseUrl = null; _config.PeerFingerprint = null; _config.PeerInstanceId = null;
        _config.Mode = StorageMode.LocalOnly;
        await SaveConfigAsync();
    }
    public string? ApiBaseUrl => _config.ApiBaseUrl;
    public string? ApiUsername => _config.ApiUsername;
    public string? ApiPassword => _config.ApiPassword;
    public string? ClientId => _config.ClientId;
    public bool AutoSyncEnabled => _config.AutoSyncEnabled;
    public int AutoSyncIntervalSeconds => _config.AutoSyncIntervalSeconds;

    public async Task SetModeAsync(StorageMode mode)
    {
        _config.Mode = mode;
        await SaveConfigAsync();
        _logger.LogInformation("Storage mode changed to {Mode}", mode);
    }

    public async Task SetApiConfigAsync(string baseUrl, string username, string password)
    {
        _config.UsePeerSync = false;
        _config.PeerFingerprint = null; _config.PeerInstanceId = null;
        _config.ApiBaseUrl = baseUrl.TrimEnd('/');
        _config.ApiUsername = username;
        _config.ApiPassword = password;
        if (string.IsNullOrEmpty(_config.ClientId))
            _config.ClientId = Guid.NewGuid().ToString("N")[..12];
        await SaveConfigAsync();
        _logger.LogInformation("API configuration updated: {BaseUrl}", baseUrl);
    }

    public async Task SetAutoSyncAsync(bool enabled, int intervalSeconds = 300)
    {
        _config.AutoSyncEnabled = enabled;
        _config.AutoSyncIntervalSeconds = Math.Max(30, intervalSeconds);
        await SaveConfigAsync();
    }

    // ─── Static helper to read config at startup (before DI) ────────

    /// <summary>
    /// Reads the storage mode from the config file. Does not require DI.
    /// Used at startup to decide which DI registrations to use.
    /// </summary>
    public static StorageMode GetStartupStorageMode()
    {
        // Remote/Sync is a Pro-only capability (FeatureFlags.RemoteApiSync) — Free must never
        // attempt a remote connection at startup, even if a persisted config (e.g. left over from
        // earlier Pro testing, or a %APPDATA% shared with a Pro install) still says otherwise.
        // Checked before the DI container exists, since CreateHost() uses this to decide which
        // repositories to register in the first place.
        if (FeatureGateResolver.DetermineCurrentEdition() == FeatureEdition.Free)
            return StorageMode.LocalOnly;

        try
        {
            var path = GetConfigFilePath();
            if (!File.Exists(path)) return StorageMode.LocalOnly;
            var json = File.ReadAllText(path);
            var data = JsonSerializer.Deserialize<StorageConfigData>(json, s_jsonOptions);
            return data?.Mode ?? StorageMode.LocalOnly;
        }
        catch
        {
            return StorageMode.LocalOnly;
        }
    }

    /// <summary>
    /// Reads the full config at startup (before DI).
    /// </summary>
    public static StorageConfigData GetStartupConfig()
    {
        try
        {
            var path = GetConfigFilePath();
            if (!File.Exists(path)) return new StorageConfigData();
            var json = File.ReadAllText(path);
            return JsonSerializer.Deserialize<StorageConfigData>(json, s_jsonOptions) ?? new StorageConfigData();
        }
        catch
        {
            return new StorageConfigData();
        }
    }

    // ─── Private helpers ────────────────────────────────────────────

    private StorageConfigData LoadConfig()
    {
        try
        {
            if (!File.Exists(_configFilePath))
            {
                var defaultConfig = new StorageConfigData();
                return defaultConfig;
            }

            var json = File.ReadAllText(_configFilePath);
            return JsonSerializer.Deserialize<StorageConfigData>(json, s_jsonOptions) ?? new StorageConfigData();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to load storage config, using defaults");
            return new StorageConfigData();
        }
    }

    private async Task SaveConfigAsync()
    {
        try
        {
            var dir = Path.GetDirectoryName(_configFilePath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            var json = JsonSerializer.Serialize(_config, s_jsonOptions);
            var temp = _configFilePath + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try { await File.WriteAllTextAsync(temp, json); File.Move(temp, _configFilePath, overwrite: true); }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to save storage config");
            throw;
        }
    }

    /// <summary>
    /// Public so callers like AppDataLocations (WinWork.UI) can report on this path without
    /// duplicating the Path.Combine here — it's LocalApplicationData, not the Roaming root most
    /// other WinWork paths use, which is exactly the kind of detail worth having one source for.
    /// </summary>
    public static string GetConfigFilePath()
    {
        var appData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(appData, "WinWork", "storage-config.json");
    }

    /// <summary>
    /// Static helper to reset storage mode (usable before DI is available).
    /// </summary>
    public static void ResetToLocalOnly()
    {
        try
        {
            var path = GetConfigFilePath();
            StorageConfigData data;
            if (File.Exists(path))
            {
                var json = File.ReadAllText(path);
                data = JsonSerializer.Deserialize<StorageConfigData>(json, s_jsonOptions) ?? new StorageConfigData();
            }
            else
            {
                data = new StorageConfigData();
            }

            data.Mode = StorageMode.LocalOnly;

            var dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                Directory.CreateDirectory(dir);

            File.WriteAllText(path, JsonSerializer.Serialize(data, s_jsonOptions));
        }
        catch
        {
            // Best-effort — the next startup will default to LocalOnly anyway if file is missing
        }
    }
}

/// <summary>
/// Serializable storage configuration data.
/// </summary>
public class StorageConfigData
{
    public bool UsePeerSync { get; set; }
    public string? PeerFingerprint { get; set; }
    public string? PeerInstanceId { get; set; }
    public StorageMode Mode { get; set; } = StorageMode.LocalOnly;
    public string? ApiBaseUrl { get; set; }
    public string? ApiUsername { get; set; }
    public string? ApiPassword { get; set; }
    public string? ClientId { get; set; }
    public bool AutoSyncEnabled { get; set; } = false;
    public int AutoSyncIntervalSeconds { get; set; } = 300;
}
