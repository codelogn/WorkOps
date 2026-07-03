using WinWork.Models;
using WinWork.Data.Repositories;
using Microsoft.Win32;

namespace WinWork.Core.Services;

/// <summary>
/// Service implementation for application settings management
/// </summary>
public class SettingsService : ISettingsService
{
    private readonly ISettingsRepository _settingsRepository;
    
    // Default settings
    private readonly Dictionary<string, string> _defaults = new()
    {
        { "Theme", "Dark" },
        { "GlobalHotkey", "Ctrl+Alt+L" },
        { "MinimizeToTray", "true" },
        { "StartWithWindows", "false" },
        { "ShowNotifications", "true" },
        { "DefaultNotificationType", "1" },
        { "AutoBackup", "true" },
        { "AutoBackupInterval", "7" },
        { "BackgroundColor", "#FF2B2D30" },
        { "BackgroundOpacity", "95" },
        { "DesktopSearchWidgetEnabled", "false" },
        { "DesktopTerminalWidgetEnabled", "false" },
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
        { "AiChat.SystemPromptExtra", "" },
        { "AiChat.Opacity", "95" },
        { "AiChat.BackgroundColor", "" },
        { "App.LastLaunchedVersion", "" },
        { "App.SchemaRevision", "0" },
        { "Upgrade.AutoBackupBeforeMigration", "true" },
        { "BackupBeforeImport", "true" },
        { "BackupFolder", "" },
        { "BackupRetentionDays", "30" },
    };

    private static readonly HashSet<string> ValidWidgetModes =
        new(StringComparer.OrdinalIgnoreCase) { "Desktop", "Normal", "Topmost" };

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
    {
        _settingsRepository = settingsRepository;
    }

    public async Task<T?> GetSettingAsync<T>(string key) where T : struct
    {
        var value = await _settingsRepository.GetValueAsync<T>(key);
        
        // If not found, try to get and convert default value
        if (!value.HasValue && _defaults.TryGetValue(key, out var defaultValue))
        {
            // Set the default value in the database and return it
            await _settingsRepository.SetValueAsync(key, defaultValue);
            return await _settingsRepository.GetValueAsync<T>(key);
        }

        return value;
    }

    public async Task<string?> GetSettingAsync(string key)
    {
        var value = await _settingsRepository.GetValueAsync(key);
        
        // If not found, use default and save it
        if (value == null && _defaults.TryGetValue(key, out var defaultValue))
        {
            await _settingsRepository.SetValueAsync(key, defaultValue);
            return defaultValue;
        }

        return value;
    }

    public async Task<bool> SetSettingAsync<T>(string key, T value) where T : struct
    {
        return await _settingsRepository.SetValueAsync(key, value);
    }

    public async Task<bool> SetSettingAsync(string key, string value)
    {
        if (string.IsNullOrWhiteSpace(key))
            return false;

        return await _settingsRepository.SetValueAsync(key, value ?? string.Empty);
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
        return value ?? 95;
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

    private async Task UpdateWindowsStartupAsync(bool enable)
    {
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
}
