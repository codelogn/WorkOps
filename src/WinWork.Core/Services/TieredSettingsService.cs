using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using WinWork.Data;
using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>
/// Known setting keys for the application
/// </summary>
public static class SettingKeys
{
    // Debug settings
    public const string DebugLogRetentionDays = "DebugLogRetentionDays";
    public const string DebugAutoCleanupEnabled = "DebugAutoCleanupEnabled";
    public const string DebugPauseBeforeStep = "DebugPauseBeforeStep";
    
    // Execution settings
    public const string ExecutionTimeoutSeconds = "ExecutionTimeoutSeconds";
    public const string MaxConcurrentExecutions = "MaxConcurrentExecutions";
    
    // Notification settings
    public const string NotificationDurationMs = "NotificationDurationMs";
    public const string NotificationPosition = "NotificationPosition";
}

/// <summary>
/// Service that provides tiered settings with cascading defaults:
/// App-specific setting -> Global setting -> Built-in default
/// </summary>
public interface ITieredSettingsService
{
    /// <summary>
    /// Get a setting value, checking app-level first, then global, then default
    /// </summary>
    Task<T> GetSettingAsync<T>(string key, int? appId = null, T? defaultValue = default) where T : struct;
    
    /// <summary>
    /// Get a string setting value with cascading fallback
    /// </summary>
    Task<string> GetSettingAsync(string key, int? appId = null, string? defaultValue = null);
    
    /// <summary>
    /// Set an app-specific setting (or global if appId is null)
    /// </summary>
    Task<bool> SetSettingAsync<T>(string key, T value, int? appId = null) where T : struct;
    
    /// <summary>
    /// Set a string setting (app-specific or global)
    /// </summary>
    Task<bool> SetSettingAsync(string key, string value, int? appId = null);
    
    /// <summary>
    /// Remove an app-specific setting (falls back to global)
    /// </summary>
    Task<bool> RemoveAppSettingAsync(string key, int appId);
    
    /// <summary>
    /// Get all settings for an app (merged with global defaults)
    /// </summary>
    Task<Dictionary<string, string>> GetAllSettingsAsync(int? appId = null);
    
    /// <summary>
    /// Get only app-specific overrides (not merged with defaults)
    /// </summary>
    Task<Dictionary<string, string>> GetAppOverridesAsync(int appId);
}

/// <summary>
/// Implementation of tiered settings with database storage
/// </summary>
public class TieredSettingsService : ITieredSettingsService
{
    private readonly IDbContextFactory<WinWorkDbContext> _dbFactory;
    private readonly ILogger<TieredSettingsService> _logger;
    
    // Built-in defaults for all settings
    private static readonly Dictionary<string, string> _builtInDefaults = new()
    {
        // Debug settings
        [SettingKeys.DebugLogRetentionDays] = "7",
        [SettingKeys.DebugAutoCleanupEnabled] = "true",
        [SettingKeys.DebugPauseBeforeStep] = "false",
        
        // Execution settings
        [SettingKeys.ExecutionTimeoutSeconds] = "300",
        [SettingKeys.MaxConcurrentExecutions] = "5",
        
        // Notification settings
        [SettingKeys.NotificationDurationMs] = "5000",
        [SettingKeys.NotificationPosition] = "BottomRight"
    };

    public TieredSettingsService(
        IDbContextFactory<WinWorkDbContext> dbFactory,
        ILogger<TieredSettingsService> logger)
    {
        _dbFactory = dbFactory;
        _logger = logger;
    }

    public async Task<T> GetSettingAsync<T>(string key, int? appId = null, T? defaultValue = default) where T : struct
    {
        var stringValue = await GetSettingAsync(key, appId, null);
        
        if (string.IsNullOrEmpty(stringValue))
        {
            return defaultValue ?? default;
        }
        
        try
        {
            if (typeof(T) == typeof(bool))
            {
                return (T)(object)bool.Parse(stringValue);
            }
            if (typeof(T) == typeof(int))
            {
                return (T)(object)int.Parse(stringValue);
            }
            if (typeof(T) == typeof(double))
            {
                return (T)(object)double.Parse(stringValue);
            }
            if (typeof(T) == typeof(long))
            {
                return (T)(object)long.Parse(stringValue);
            }
            
            return (T)Convert.ChangeType(stringValue, typeof(T));
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to parse setting {Key} value '{Value}' as {Type}", 
                key, stringValue, typeof(T).Name);
            return defaultValue ?? default;
        }
    }

    public async Task<string> GetSettingAsync(string key, int? appId = null, string? defaultValue = null)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        
        // 1. Try app-specific setting first
        if (appId.HasValue)
        {
            var appSetting = await db.AppSpecificSettings
                .FirstOrDefaultAsync(s => s.AppId == appId.Value && s.Key == key);
            
            if (appSetting != null)
            {
                _logger.LogDebug("Found app-specific setting {Key} for app {AppId}", key, appId);
                return appSetting.Value;
            }
        }
        
        // 2. Try global setting
        var globalSetting = await db.AppSettings
            .FirstOrDefaultAsync(s => s.Key == key);
        
        if (globalSetting != null)
        {
            _logger.LogDebug("Found global setting {Key}", key);
            return globalSetting.Value;
        }
        
        // 3. Fall back to built-in default
        if (_builtInDefaults.TryGetValue(key, out var builtInDefault))
        {
            _logger.LogDebug("Using built-in default for setting {Key}", key);
            return builtInDefault;
        }
        
        // 4. Final fallback
        return defaultValue ?? string.Empty;
    }

    public async Task<bool> SetSettingAsync<T>(string key, T value, int? appId = null) where T : struct
    {
        return await SetSettingAsync(key, value.ToString() ?? string.Empty, appId);
    }

    public async Task<bool> SetSettingAsync(string key, string value, int? appId = null)
    {
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            
            if (appId.HasValue)
            {
                // Set app-specific setting
                var existing = await db.AppSpecificSettings
                    .FirstOrDefaultAsync(s => s.AppId == appId.Value && s.Key == key);
                
                if (existing != null)
                {
                    existing.Value = value;
                    existing.UpdatedAt = DateTime.UtcNow;
                }
                else
                {
                    db.AppSpecificSettings.Add(new AppSetting
                    {
                        AppId = appId.Value,
                        Key = key,
                        Value = value,
                        UpdatedAt = DateTime.UtcNow
                    });
                }
                
                _logger.LogDebug("Set app-specific setting {Key} for app {AppId}", key, appId);
            }
            else
            {
                // Set global setting
                var existing = await db.AppSettings
                    .FirstOrDefaultAsync(s => s.Key == key);
                
                if (existing != null)
                {
                    existing.Value = value;
                    existing.UpdatedAt = DateTime.UtcNow;
                }
                else
                {
                    db.AppSettings.Add(new AppSettings
                    {
                        Key = key,
                        Value = value,
                        UpdatedAt = DateTime.UtcNow
                    });
                }
                
                _logger.LogDebug("Set global setting {Key}", key);
            }
            
            await db.SaveChangesAsync();
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to set setting {Key}", key);
            return false;
        }
    }

    public async Task<bool> RemoveAppSettingAsync(string key, int appId)
    {
        try
        {
            await using var db = await _dbFactory.CreateDbContextAsync();
            
            var setting = await db.AppSpecificSettings
                .FirstOrDefaultAsync(s => s.AppId == appId && s.Key == key);
            
            if (setting != null)
            {
                db.AppSpecificSettings.Remove(setting);
                await db.SaveChangesAsync();
                _logger.LogDebug("Removed app-specific setting {Key} for app {AppId}", key, appId);
            }
            
            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to remove app setting {Key} for app {AppId}", key, appId);
            return false;
        }
    }

    public async Task<Dictionary<string, string>> GetAllSettingsAsync(int? appId = null)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        
        // Start with built-in defaults
        var result = new Dictionary<string, string>(_builtInDefaults);
        
        // Layer on global settings
        var globalSettings = await db.AppSettings.ToListAsync();
        foreach (var setting in globalSettings)
        {
            result[setting.Key] = setting.Value;
        }
        
        // Layer on app-specific settings if specified
        if (appId.HasValue)
        {
            var appSettings = await db.AppSpecificSettings
                .Where(s => s.AppId == appId.Value)
                .ToListAsync();
            
            foreach (var setting in appSettings)
            {
                result[setting.Key] = setting.Value;
            }
        }
        
        return result;
    }

    public async Task<Dictionary<string, string>> GetAppOverridesAsync(int appId)
    {
        await using var db = await _dbFactory.CreateDbContextAsync();
        
        return await db.AppSpecificSettings
            .Where(s => s.AppId == appId)
            .ToDictionaryAsync(s => s.Key, s => s.Value);
    }
}
