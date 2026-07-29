using WinWork.Models;

namespace WinWork.Core.Services;

/// <summary>
/// Service interface for application settings management
/// </summary>
public interface ISettingsService
{
    Task<T?> GetSettingAsync<T>(string key) where T : struct;
    Task<string?> GetSettingAsync(string key);
    Task<bool> SetSettingAsync<T>(string key, T value) where T : struct;
    Task<bool> SetSettingAsync(string key, string value);
    Task<IEnumerable<AppSettings>> GetAllSettingsAsync();
    Task<bool> ResetToDefaultsAsync();
    
    // Convenience methods for common settings
    Task<string> GetThemeAsync();
    Task<bool> SetThemeAsync(string theme);
    Task<string> GetGlobalHotkeyAsync();
    Task<bool> SetGlobalHotkeyAsync(string hotkey);
    Task<bool> GetMinimizeToTrayAsync();
    Task<bool> SetMinimizeToTrayAsync(bool minimizeToTray);
    Task<bool> GetStartWithWindowsAsync();
    Task<bool> SetStartWithWindowsAsync(bool startWithWindows);
    Task<bool> GetShowNotificationsAsync();
    Task<bool> SetShowNotificationsAsync(bool showNotifications);
    Task<int> GetDefaultNotificationTypeAsync();
    Task<bool> SetDefaultNotificationTypeAsync(int notificationType);
    Task<string> GetBackgroundColorAsync();
    Task<bool> SetBackgroundColorAsync(string color);
    Task<int> GetBackgroundOpacityAsync();
    Task<bool> SetBackgroundOpacityAsync(int opacity);
    Task<string> GetTrayMenuBackgroundColorAsync();
    Task<bool> SetTrayMenuBackgroundColorAsync(string color);
    Task<int> GetTrayMenuOpacityAsync();
    Task<bool> SetTrayMenuOpacityAsync(int opacity);

    // Dropdown background color
    Task<string> GetDropdownBackgroundColorAsync();
    Task<bool> SetDropdownBackgroundColorAsync(string color);

    // WebView window settings
    Task<int> GetWebViewOpacityAsync();
    Task<bool> SetWebViewOpacityAsync(int opacity);

    // AI Chat window settings (used when common window style is off)
    Task<int> GetAiChatOpacityAsync();
    Task<bool> SetAiChatOpacityAsync(int opacity);
    Task<string> GetAiChatBackgroundColorAsync();
    Task<bool> SetAiChatBackgroundColorAsync(string color);

    // Terminal specific settings
    Task<string> GetTerminalPowerShellPathAsync();
    Task<bool> SetTerminalPowerShellPathAsync(string path);
    Task<string> GetTerminalGitBashPathAsync();
    Task<bool> SetTerminalGitBashPathAsync(string path);
    Task<string> GetTerminalCmdPathAsync();
    Task<bool> SetTerminalCmdPathAsync(string path);
    Task<string> GetDefaultTerminalAsync();
    Task<bool> SetDefaultTerminalAsync(string terminal);

    Task<bool> GetDesktopSearchWidgetEnabledAsync();
    Task<bool> SetDesktopSearchWidgetEnabledAsync(bool enabled);
    Task<bool> GetDesktopTerminalWidgetEnabledAsync();
    Task<bool> SetDesktopTerminalWidgetEnabledAsync(bool enabled);

    // Widget display modes: "Desktop" | "Normal" | "Topmost"
    Task<string> GetWidgetModeAsync(string widgetKey);
    Task<bool> SetWidgetModeAsync(string widgetKey, string mode);

    Task<bool> GetWidgetControlBarEnabledAsync();
    Task<bool> SetWidgetControlBarEnabledAsync(bool enabled);
    Task<bool> GetBrowserBodySearchEnabledAsync();
    Task<bool> SetBrowserBodySearchEnabledAsync(bool enabled);

    Task<bool> GetUseCommonWindowStyleAsync();
    Task<bool> SetUseCommonWindowStyleAsync(bool value);

    Task<bool> GetHorizontalDockEnabledAsync();
    Task<bool> SetHorizontalDockEnabledAsync(bool enabled);

    // Animated lighting window effect. Style is one of:
    // "Off" | "Breathing Glow" | "Rotating Rainbow" | "Rainbow Glow"
    Task<string> GetAnimatedLightingEffectStyleAsync();
    Task<bool> SetAnimatedLightingEffectStyleAsync(string style);
    Task<string> GetAnimatedLightingEffectColorAsync();
    Task<bool> SetAnimatedLightingEffectColorAsync(string color);
    Task<bool> GetAnimatedLightingEffectDimOnUnfocusAsync();
    Task<bool> SetAnimatedLightingEffectDimOnUnfocusAsync(bool value);
    // CSV of window target keys the effect applies to (see WindowGlowTargets in the UI layer).
    Task<string> GetAnimatedLightingEffectTargetsAsync();
    Task<bool> SetAnimatedLightingEffectTargetsAsync(string targetsCsv);
}
