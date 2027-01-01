using System.Collections.Concurrent;
using WinWork.Models;
using WinWork.Data.Repositories;
using WinWork.Core.Utils;
using Microsoft.Win32;

namespace WinWork.Core.Services;

/// <summary>
/// Service implementation for application settings management
/// </summary>
public class SettingsService : ISettingsService
{
    private readonly ISettingsRepository _settingsRepository;
    private ConcurrentDictionary<string, string>? _cache;
    private bool _cacheIsProvisional;
    private readonly SemaphoreSlim _cacheLock = new(1, 1);
    
    // Default settings
    private readonly Dictionary<string, string> _defaults = new()
    {
#if !WINDOWS
        { "Mac.Hotkey.QuickNotes", "Cmd+Option+N" },
        { "Mac.Hotkey.Search", "Cmd+Shift+Space" },
        { "Mac.Tray.Enabled", "true" },
        { "Mac.Weather.Enabled", "false" },
        { "Mac.RecentItems.Enabled", "false" },
#endif
        { "PeerSync.Enabled", "false" },
        { "PeerSync.Port", "47820" },
        { "PeerSync.InstanceName", "" },
        { "PeerSync.InstanceId", "" },
        { "PeerSync.ApiKeyHash", "" },
        { "PeerSync.ShareServerPasswords", "false" },
        { "PeerSync.Troubleshooting", "false" },
        { "PeerSync.Files.Enabled", "false" },
        { "PeerSync.Files.ReceiveFolder", "" },
        { "PeerSync.Files.FolderEnabled", "false" },
        { "PeerSync.Files.FolderPath", "" },
        { "PeerSync.Chat.Sounds", "true" },
        { "PeerSync.Chat.Notifications", "true" },
        { "PeerSync.Chat.Opens", "true" },
        { "Theme", "Dark" },
        { "GlobalHotkey", "Ctrl+Alt+L" },
        { "Hotkey.GlobalSearch", "Ctrl+Shift+W" },
        { "Hotkey.ToggleControlBar", "Ctrl+Shift+B" },
        { "Hotkey.QuickNotes", "Ctrl+Alt+N" },
        { "QuickNotes.Left", "" },
        { "QuickNotes.Top", "" },
        { "QuickNotes.Expanded", "false" },
        { "Widget.QuickNotes.Mode", "Topmost" },
        { "MinimizeToTray", "true" },
        { "TrayMenuOpenOnHover", "true" },
        { "StartWithWindows", "false" },
        { "ShowNotifications", "true" },
        { "DefaultNotificationType", "1" },
        { "AutoBackup", "true" },
        { "AutoBackupInterval", "7" },
        { "BackgroundColor", "#FF2B2D30" },
        { "BackgroundOpacity", "95" },
        { "DesktopSearchWidgetEnabled", "false" },
        { "DesktopTerminalWidgetEnabled", "false" },
        { "RecentItems.IncludeWebsites", "false" },
        { "Widget.RecentItems.Mode", "Normal" },
        { "RecentItems.Left", "" },
        { "RecentItems.Top", "" },
        { "Weather.City", "" },
        { "Weather.Unit", WeatherService.DefaultUnit(System.Globalization.CultureInfo.CurrentCulture) },
        { "Weather.Cache", "" },
        { "Mac.Weather.Left", "" },
        { "Mac.Weather.Top", "" },
        { "Weather.Left", "" },
        { "Weather.Top", "" },
        { "Widget.Weather.Mode", "Normal" },
        { "Widget.SearchBar.Mode", "Topmost" },
        { "Widget.TerminalWorkspace.Mode", "Normal" },
        { "Widget.EdgeDock.Mode", "Topmost" },
        { "Widget.DockBar.Mode", "Topmost" },
        { "WidgetControlBarEnabled", "false" },
        { "BrowserBodySearchEnabled", "false" },
        { "UseCommonWindowStyle", "true" },
        { "EdgeDockPinned", "false" },
        { "HorizontalDockEnabled", "false" },
        { "AiChat.Enabled", "false" },
        { "AiChat.IntegrationMode", "DirectTools" },
        { "AiChat.Provider", "OpenAI" },
        { "AiChat.Model", "gpt-4o-mini" },
        { "AiChat.BaseUrl", "" },
        { "AiChat.MaxToolIterations", "8" },
        { "AiChat.ConfirmDestructiveActions", "true" },
        { "AiChat.AutoStartMcpServer", "true" },
        { "BrowserBridge.Enabled", "true" },
        { "BrowserBridge.Port", "5838" },
        { "BrowserBridge.ApiKey", "" },
        { "BrowserBridge.DefaultFolder", "Browser" },
        { "AiChat.SystemPromptExtra", "" },
        { "AiChat.Opacity", "95" },
        { "AiChat.BackgroundColor", "" },
        { "bulktodo.openParentTabs", "" },
        { "App.LastLaunchedVersion", "" },
        { "App.SchemaRevision", "0" },
        { "Upgrade.AutoBackupBeforeMigration", "true" },
        { "BackupBeforeImport", "true" },
        { "BackupFolder", "" },
        { "BackupRetentionDays", "30" },
        { "ToDo.SortColumn", "Updated" },
        { "ToDo.SortAscending", "false" },
        { "AnimatedLightingEffectStyle", "Off" },
        { "AnimatedLightingEffectColor", "#0A84FF" },
        { "AnimatedLightingEffectDimOnUnfocus", "true" },
        { "AnimatedLightingEffectTargets", "DockBar" },
    };

    private static readonly HashSet<string> ValidWidgetModes =
        new(StringComparer.OrdinalIgnoreCase) { "Desktop", "Normal", "Topmost" };

    private static readonly HashSet<string> ValidLightingStyles =
        new(StringComparer.OrdinalIgnoreCase) { "Off", "Breathing Glow", "Rotating Rainbow", "Rainbow Glow" };

    public async Task<string> GetWidgetModeAsync(string widgetKey)
    {
        var key = $"Widget.{widgetKey}.Mode";
        var value = await GetSettingAsync(key);
        return ValidWidgetModes.Contains(value ?? "") ? value! : "Topmost";
    }

    public async Task<bool> SetWidgetModeAsync(string widgetKey, string mode)
    {
        if (!ValidWidgetModes.Contains(mode)) return false;
        return await SetSettingAsync($"Widget.{widgetKey}.Mode", mode);
    }
    
    // Convenience accessors for terminal settings
    public async Task<string> GetTerminalPowerShellPathAsync()
    {
        var val = await GetSettingAsync("Terminal.PowerShellPath");
        if (string.IsNullOrWhiteSpace(val)) return "powershell.exe";
        return val;
    }

    public async Task<bool> SetTerminalPowerShellPathAsync(string path)
    {
        return await SetSettingAsync("Terminal.PowerShellPath", path ?? string.Empty);
    }

    public async Task<string> GetTerminalGitBashPathAsync()
    {
        var val = await GetSettingAsync("Terminal.GitBashPath");
        if (string.IsNullOrWhiteSpace(val)) return string.Empty;
        return val;
    }

    public async Task<bool> SetTerminalGitBashPathAsync(string path)
    {
        return await SetSettingAsync("Terminal.GitBashPath", path ?? string.Empty);
    }

    public async Task<string> GetTerminalCmdPathAsync()
    {
        var val = await GetSettingAsync("Terminal.CmdPath");
        if (string.IsNullOrWhiteSpace(val)) return "cmd.exe";
        return val;
    }

    public async Task<bool> SetTerminalCmdPathAsync(string path)
    {
        return await SetSettingAsync("Terminal.CmdPath", path ?? string.Empty);
    }

    public async Task<string> GetDefaultTerminalAsync()
    {
        return await GetSettingAsync("Terminal.Default") ?? "PowerShell";
    }

    public async Task<bool> SetDefaultTerminalAsync(string terminal)
    {
        if (string.IsNullOrWhiteSpace(terminal)) return false;
        var valid = new[] { "PowerShell", "Git Bash", "CMD" };
        if (!valid.Contains(terminal, StringComparer.OrdinalIgnoreCase)) return false;
        return await SetSettingAsync("Terminal.Default", terminal);
    }

    public async Task<bool> GetWidgetControlBarEnabledAsync()
    {
        var value = await GetSettingAsync<bool>("WidgetControlBarEnabled");
        return value ?? false;
    }

    public async Task<bool> SetWidgetControlBarEnabledAsync(bool enabled)
    {
        return await SetSettingAsync("WidgetControlBarEnabled", enabled);
    }

    public async Task<bool> GetBrowserBodySearchEnabledAsync()
    {
        var value = await GetSettingAsync<bool>("BrowserBodySearchEnabled");
        return value ?? false;
    }

    public async Task<bool> SetBrowserBodySearchEnabledAsync(bool enabled)
    {
        return await SetSettingAsync("BrowserBodySearchEnabled", enabled);
    }

    public async Task<bool> GetUseCommonWindowStyleAsync()
    {
        var value = await GetSettingAsync<bool>("UseCommonWindowStyle");
        return value ?? true;
    }

    public async Task<bool> SetUseCommonWindowStyleAsync(bool value)
    {
        return await SetSettingAsync("UseCommonWindowStyle", value);
    }

    public async Task<bool> GetHorizontalDockEnabledAsync()
    {
        var value = await GetSettingAsync<bool>("HorizontalDockEnabled");
        return value ?? false;
    }

    public async Task<bool> SetHorizontalDockEnabledAsync(bool enabled)
    {
        return await SetSettingAsync("HorizontalDockEnabled", enabled);
    }

    public async Task<string> GetAnimatedLightingEffectStyleAsync()
    {
        var value = await GetSettingAsync("AnimatedLightingEffectStyle");
        return ValidLightingStyles.Contains(value ?? "") ? value! : "Off";
    }

    public async Task<bool> SetAnimatedLightingEffectStyleAsync(string style)
    {
        if (!ValidLightingStyles.Contains(style ?? "")) return false;
        return await SetSettingAsync("AnimatedLightingEffectStyle", style!);
    }

    public async Task<string> GetAnimatedLightingEffectColorAsync()
    {
        var value = await GetSettingAsync("AnimatedLightingEffectColor");
        return string.IsNullOrWhiteSpace(value) ? "#0A84FF" : value;
    }

    public async Task<bool> SetAnimatedLightingEffectColorAsync(string color)
    {
        return await SetSettingAsync("AnimatedLightingEffectColor", color ?? string.Empty);
    }

    public async Task<bool> GetAnimatedLightingEffectDimOnUnfocusAsync()
    {
        var value = await GetSettingAsync<bool>("AnimatedLightingEffectDimOnUnfocus");
        return value ?? true;
    }

    public async Task<bool> SetAnimatedLightingEffectDimOnUnfocusAsync(bool value)
    {
        return await SetSettingAsync("AnimatedLightingEffectDimOnUnfocus", value);
    }

    public async Task<string> GetAnimatedLightingEffectTargetsAsync()
    {
        var value = await GetSettingAsync("AnimatedLightingEffectTargets");
        return value ?? "DockBar";
    }

    public async Task<bool> SetAnimatedLightingEffectTargetsAsync(string targetsCsv)
    {
        return await SetSettingAsync("AnimatedLightingEffectTargets", targetsCsv ?? string.Empty);
    }

    public async Task<bool> GetDesktopSearchWidgetEnabledAsync()
    {
        var value = await GetSettingAsync<bool>("DesktopSearchWidgetEnabled");
        return value ?? false;
    }

    public async Task<bool> SetDesktopSearchWidgetEnabledAsync(bool enabled)
    {
        return await SetSettingAsync("DesktopSearchWidgetEnabled", enabled);
    }

    public async Task<bool> GetDesktopTerminalWidgetEnabledAsync()
    {
        var value = await GetSettingAsync<bool>("DesktopTerminalWidgetEnabled");
        return value ?? false;
    }

    public async Task<bool> SetDesktopTerminalWidgetEnabledAsync(bool enabled)
    {
        return await SetSettingAsync("DesktopTerminalWidgetEnabled", enabled);
    }

    public async Task<bool> GetShowNotificationsAsync()
    {
        var value = await GetSettingAsync<bool>("ShowNotifications");
        return value ?? true;
    }

    public async Task<bool> SetShowNotificationsAsync(bool showNotifications)
    {
        return await SetSettingAsync("ShowNotifications", showNotifications);
    }

    public async Task<int> GetDefaultNotificationTypeAsync()
    {
        var value = await GetSettingAsync<int>("DefaultNotificationType");
        var resolved = value ?? 1;

        if (resolved < 1 || resolved > 3)
        {
            resolved = 1;
        }

        if (value != resolved)
        {
            await SetSettingAsync("DefaultNotificationType", resolved);
        }

        return resolved;
    }

    public async Task<bool> SetDefaultNotificationTypeAsync(int notificationType)
    {
        if (notificationType < 1 || notificationType > 3)
            return false;

        return await SetSettingAsync("DefaultNotificationType", notificationType);
    }

    public SettingsService(ISettingsRepository settingsRepository)
        : this(settingsRepository, FeatureGateResolver.DetermineCurrentEdition())
    {
    }

    public SettingsService(ISettingsRepository settingsRepository, FeatureEdition edition)
    {
        _settingsRepository = settingsRepository;

        if (edition == FeatureEdition.Free)
            _defaults["BackgroundOpacity"] = "80";
    }

    private async Task EnsureCacheLoadedAsync()
    {
        if (_cache != null && !_cacheIsProvisional)
            return;

        await _cacheLock.WaitAsync();
        try
        {
            if (_cache != null && !_cacheIsProvisional)
                return;

            try
            {
                var all = await _settingsRepository.GetAllAsync();
                _cache = new ConcurrentDictionary<string, string>(
                    all.ToDictionary(s => s.Key, s => s.Value ?? string.Empty, StringComparer.Ordinal));
                _cacheIsProvisional = false;
            }
            catch (Exception ex) when (IsMissingSettingsTable(ex))
            {
                // First launch before schema initialization: the AppSettings table doesn't
                // exist yet. Serve an empty, provisional cache so callers fall back to defaults
                // without crashing. It is reloaded automatically once the table is created.
                _cache = new ConcurrentDictionary<string, string>(StringComparer.Ordinal);
                _cacheIsProvisional = true;
            }
        }
        finally
        {
            _cacheLock.Release();
        }
    }

    private static bool IsMissingSettingsTable(Exception ex)
    {
        for (var current = ex; current != null; current = current.InnerException)
        {
            if (current.Message.IndexOf("no such table", StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
        }

        return false;
    }

    private void UpdateCache(string key, string value)
    {
        _cache?.AddOrUpdate(key, value, (_, _) => value);
    }

    private void InvalidateCache()
    {
        _cache = null;
        _cacheIsProvisional = false;
    }

    public async Task<T?> GetSettingAsync<T>(string key) where T : struct
    {
        await EnsureCacheLoadedAsync();

        if (_cache!.TryGetValue(key, out var cached) && TryConvertStruct<T>(cached, out var parsed))
            return parsed;

        var value = await _settingsRepository.GetValueAsync<T>(key);
        
        // If not found, try to get and convert default value
        if (!value.HasValue && _defaults.TryGetValue(key, out var defaultValue))
        {
            await _settingsRepository.SetValueAsync(key, defaultValue);
            UpdateCache(key, defaultValue);
            return await _settingsRepository.GetValueAsync<T>(key);
        }

        if (value.HasValue && _cache.ContainsKey(key) == false)
            UpdateCache(key, value.Value.ToString() ?? string.Empty);

        return value;
    }

    public async Task<string?> GetSettingAsync(string key)
    {
        await EnsureCacheLoadedAsync();

        if (_cache!.TryGetValue(key, out var cached))
            return cached;

        var value = await _settingsRepository.GetValueAsync(key);
        
        // If not found, use default and save it
        if (value == null && _defaults.TryGetValue(key, out var defaultValue))
        {
            await _settingsRepository.SetValueAsync(key, defaultValue);
            UpdateCache(key, defaultValue);
            return defaultValue;
        }

        if (value != null)
            UpdateCache(key, value);

        return value;
    }

    public async Task<bool> SetSettingAsync<T>(string key, T value) where T : struct
    {
        var result = await _settingsRepository.SetValueAsync(key, value);
        if (result)
        {
            await EnsureCacheLoadedAsync();
            UpdateCache(key, FormatStructValue(value));
        }
        return result;
    }

    public async Task<bool> SetSettingAsync(string key, string value)
    {
        if (string.IsNullOrWhiteSpace(key))
            return false;

        var result = await _settingsRepository.SetValueAsync(key, value ?? string.Empty);
        if (result)
        {
            await EnsureCacheLoadedAsync();
            UpdateCache(key, value ?? string.Empty);
        }
        return result;
    }

    private static bool TryConvertStruct<T>(string value, out T result) where T : struct
    {
        result = default;
        if (string.IsNullOrEmpty(value))
            return false;

        try
        {
            if (typeof(T) == typeof(bool) && bool.TryParse(value, out var b))
            {
                result = (T)(object)b;
                return true;
            }
            if (typeof(T) == typeof(int) && int.TryParse(value, out var i))
            {
                result = (T)(object)i;
                return true;
            }
            if (typeof(T) == typeof(double) && double.TryParse(value, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d))
            {
                result = (T)(object)d;
                return true;
            }
            if (typeof(T) == typeof(DateTime) && DateTime.TryParse(value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dt))
            {
                result = (T)(object)dt;
                return true;
            }
        }
        catch { }

        return false;
    }

    private static string FormatStructValue<T>(T value) where T : struct
    {
        if (typeof(T) == typeof(bool))
            return value.ToString()?.ToLower() ?? "false";
        if (typeof(T) == typeof(double))
            return ((double)(object)value).ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (typeof(T) == typeof(DateTime))
            return ((DateTime)(object)value).ToString("O", System.Globalization.CultureInfo.InvariantCulture);
        return value.ToString() ?? string.Empty;
    }

    public async Task<IEnumerable<AppSettings>> GetAllSettingsAsync()
    {
        return await _settingsRepository.GetAllAsync();
    }

    public async Task<bool> ResetToDefaultsAsync()
    {
        try
        {
            foreach (var (key, value) in _defaults)
            {
                await _settingsRepository.SetValueAsync(key, value);
            }
            InvalidateCache();
            return true;
        }
        catch
        {
            return false;
        }
    }

    // Convenience methods for common settings
    public async Task<string> GetThemeAsync()
    {
        return await GetSettingAsync("Theme") ?? "Dark";
    }

    public async Task<bool> SetThemeAsync(string theme)
    {
        if (string.IsNullOrWhiteSpace(theme))
            return false;

        var validThemes = new[] { "Light", "Dark", "Auto" };
        if (!validThemes.Contains(theme, StringComparer.OrdinalIgnoreCase))
            return false;

        return await SetSettingAsync("Theme", theme);
    }

    public async Task<string> GetGlobalHotkeyAsync()
    {
        return await GetSettingAsync("GlobalHotkey") ?? "Ctrl+Alt+L";
    }

    public async Task<bool> SetGlobalHotkeyAsync(string hotkey)
    {
        if (string.IsNullOrWhiteSpace(hotkey))
            return false;

        // Basic validation for hotkey format
        if (!IsValidHotkey(hotkey))
            return false;

        return await SetSettingAsync("GlobalHotkey", hotkey);
    }

    public async Task<bool> GetMinimizeToTrayAsync()
    {
        var value = await GetSettingAsync<bool>("MinimizeToTray");
        return value ?? true;
    }

    public async Task<bool> SetMinimizeToTrayAsync(bool minimizeToTray)
    {
        return await SetSettingAsync("MinimizeToTray", minimizeToTray);
    }

    public async Task<bool> GetStartWithWindowsAsync()
    {
        var value = await GetSettingAsync<bool>("StartWithWindows");
        return value ?? false;
    }

    public async Task<bool> SetStartWithWindowsAsync(bool startWithWindows)
    {
        var success = await SetSettingAsync("StartWithWindows", startWithWindows);
        
        if (success)
        {
            // In a real implementation, you would also update Windows registry
            // to actually enable/disable startup with Windows
            await UpdateWindowsStartupAsync(startWithWindows);
        }

        return success;
    }

    public async Task<string> GetBackgroundColorAsync()
    {
        return await GetSettingAsync("BackgroundColor") ?? "#FF2B2D30";
    }

    public async Task<bool> SetBackgroundColorAsync(string color)
    {
        if (string.IsNullOrWhiteSpace(color))
            return false;

        // Basic validation for hex color format
        if (!IsValidHexColor(color))
            return false;

        return await SetSettingAsync("BackgroundColor", color);
    }

    public async Task<int> GetBackgroundOpacityAsync()
    {
        var value = await GetSettingAsync<int>("BackgroundOpacity");
        return value ?? (int.TryParse(_defaults["BackgroundOpacity"], out var defaultOpacity) ? defaultOpacity : 95);
    }

    public async Task<bool> SetBackgroundOpacityAsync(int opacity)
    {
        if (opacity < 10 || opacity > 100)
            return false;

        return await SetSettingAsync("BackgroundOpacity", opacity);
    }

    public async Task<string> GetTrayMenuBackgroundColorAsync()
    {
        return await GetSettingAsync("TrayMenuBackgroundColor") ?? "#1E1E1E";
    }

    public async Task<bool> SetTrayMenuBackgroundColorAsync(string color)
    {
        if (string.IsNullOrWhiteSpace(color))
            return false;

        // Basic validation for hex color format
        if (!IsValidHexColor(color))
            return false;

        return await SetSettingAsync("TrayMenuBackgroundColor", color);
    }

    public async Task<int> GetTrayMenuOpacityAsync()
    {
        var value = await GetSettingAsync<int>("TrayMenuOpacity");
        return value ?? 100;
    }

    public async Task<bool> SetTrayMenuOpacityAsync(int opacity)
    {
        if (opacity < 50 || opacity > 100)
            return false;

        return await SetSettingAsync("TrayMenuOpacity", opacity);
    }

    public async Task<string> GetDropdownBackgroundColorAsync()
    {
        return await GetSettingAsync("DropdownBackgroundColor") ?? "#E6000000";
    }

    public async Task<bool> SetDropdownBackgroundColorAsync(string color)
    {
        if (string.IsNullOrWhiteSpace(color))
            return false;

        if (!IsValidHexColor(color))
            return false;

        return await SetSettingAsync("DropdownBackgroundColor", color);
    }

    public async Task<int> GetWebViewOpacityAsync()
    {
        var value = await GetSettingAsync<int>("WebViewOpacity");
        return value ?? 85;
    }

    public async Task<bool> SetWebViewOpacityAsync(int opacity)
    {
        if (opacity < 20 || opacity > 100)
            return false;

        return await SetSettingAsync("WebViewOpacity", opacity);
    }

    public async Task<int> GetAiChatOpacityAsync()
    {
        var value = await GetSettingAsync<int>("AiChat.Opacity");
        return value ?? 95;
    }

    public async Task<bool> SetAiChatOpacityAsync(int opacity)
    {
        if (opacity < 20 || opacity > 100)
            return false;

        return await SetSettingAsync("AiChat.Opacity", opacity);
    }

    public async Task<string> GetAiChatBackgroundColorAsync()
    {
        return await GetSettingAsync("AiChat.BackgroundColor") ?? string.Empty;
    }

    public async Task<bool> SetAiChatBackgroundColorAsync(string color)
    {
        if (string.IsNullOrWhiteSpace(color))
            return await SetSettingAsync("AiChat.BackgroundColor", string.Empty);

        if (!IsValidHexColor(color))
            return false;

        return await SetSettingAsync("AiChat.BackgroundColor", color);
    }

    private bool IsValidHexColor(string color)
    {
        if (string.IsNullOrWhiteSpace(color))
            return false;

        // Check if it's a valid hex color (with or without #)
        var pattern = @"^#?([A-Fa-f0-9]{6}|[A-Fa-f0-9]{8})$";
        return System.Text.RegularExpressions.Regex.IsMatch(color, pattern);
    }

    private bool IsValidHotkey(string hotkey)
    {
        if (string.IsNullOrWhiteSpace(hotkey))
            return false;

        // Basic validation - should contain at least one modifier key
        var validModifiers = new[] { "Ctrl", "Alt", "Shift", "Win" };
        return validModifiers.Any(modifier => hotkey.Contains(modifier, StringComparison.OrdinalIgnoreCase));
    }

#if WINDOWS
    // Must match the manifest's <uap5:StartupTask TaskId="..."> exactly (Package.appxmanifest).
    private const string StartupTaskId = "WinWorkStartupTask";

    private async Task UpdateWindowsStartupAsync(bool enable)
    {
        if (PackagedAppHelper.IsPackaged)
        {
            await UpdateStartupTaskAsync(enable);
            return;
        }

        await Task.Run(() =>
        {
            try
            {
                using var key = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Run", true);
                if (enable)
                {
                    var appPath = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
                    if (appPath != null)
                    {
                        // Add --startup flag to indicate it was launched at Windows startup
                        key?.SetValue("WinWork", $"\"{appPath}\" --startup");
                    }
                }
                else
                {
                    key?.DeleteValue("WinWork", false);
                }
            }
            catch (Exception ex)
            {
                // Log registry access errors but don't throw
                System.Diagnostics.Debug.WriteLine($"Registry update failed: {ex.Message}");
            }
        });
    }

    /// <summary>
    /// Packaged (MSIX) equivalent of <see cref="UpdateWindowsStartupAsync"/> — the classic Run-key
    /// write is virtualized away under MSIX, so packaged builds declare the task in the manifest
    /// and toggle it through this WinRT API instead.
    /// </summary>
    private static async Task UpdateStartupTaskAsync(bool enable)
    {
        try
        {
            var task = await Windows.ApplicationModel.StartupTask.GetAsync(StartupTaskId);
            if (enable)
            {
                if (task.State is Windows.ApplicationModel.StartupTaskState.Disabled)
                    await task.RequestEnableAsync();
            }
            else
            {
                task.Disable();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"StartupTask update failed: {ex.Message}");
        }
    }
#else
    // Startup-at-login is host-specific; portable settings never write Windows state.
    private static Task UpdateWindowsStartupAsync(bool enable) => Task.CompletedTask;
#endif
}
