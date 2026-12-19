using WinWork.Core.Interfaces;
using WinWork.Core.Services;

namespace WinWork.Core.BrowserBridge;

/// <summary>
/// Setting keys for the Browser Bridge plus the start-from-settings routine used at app
/// startup and by the Settings page.
/// </summary>
public static class BrowserBridgeSettings
{
    public const string EnabledKey = "BrowserBridge.Enabled";
    public const string PortKey = "BrowserBridge.Port";
    public const string ApiKeyKey = "BrowserBridge.ApiKey";
    public const string DefaultFolderKey = "BrowserBridge.DefaultFolder";

    /// <summary>Ports below 1024 need elevation on some systems; reject them and garbage.</summary>
    public static int ParsePort(string? value)
    {
        return int.TryParse(value?.Trim(), out var port) && port is >= 1024 and <= 65535
            ? port
            : BrowserBridgeRules.DefaultPort;
    }

    /// <summary>Returns the stored pairing key, generating and persisting one if none exists.</summary>
    public static async Task<string> EnsureApiKeyAsync(ISettingsService settings)
    {
        var key = (await settings.GetSettingAsync(ApiKeyKey))?.Trim();
        if (!string.IsNullOrEmpty(key)) return key;

        key = BrowserBridgeRules.GenerateKey();
        await settings.SetSettingAsync(ApiKeyKey, key);
        return key;
    }

    /// <summary>Replaces the pairing key. The extension must be re-paired afterwards.</summary>
    public static async Task<string> RegenerateApiKeyAsync(ISettingsService settings)
    {
        var key = BrowserBridgeRules.GenerateKey();
        await settings.SetSettingAsync(ApiKeyKey, key);
        return key;
    }

    public static async Task<bool> IsEnabledAsync(ISettingsService settings)
    {
        var raw = await settings.GetSettingAsync(EnabledKey);
        return !bool.TryParse(raw, out var enabled) || enabled; // default: on
    }

    /// <summary>GET /api/v1/appearance: the WorkOps theme and window background colour for "Match WorkOps".</summary>
    public static async Task<BridgeAppearance> GetAppearanceAsync(ISettingsService settings) =>
        BrowserBridgeAppearance.Build(await settings.GetThemeAsync(), await settings.GetBackgroundColorAsync(), await settings.GetBackgroundOpacityAsync());

    /// <summary>
    /// Starts, restarts or stops the bridge to match the stored settings.
    /// Returns true when the bridge is running afterwards. Start failures are recorded in
    /// <see cref="IBrowserBridgeService.LastError"/> rather than thrown.
    /// </summary>
    public static async Task<bool> ApplyAsync(ISettingsService settings, IBrowserBridgeService bridge)
    {
        if (!await IsEnabledAsync(settings))
        {
            if (bridge.IsRunning) await bridge.StopAsync();
            return false;
        }

        var port = ParsePort(await settings.GetSettingAsync(PortKey));
        var key = await EnsureApiKeyAsync(settings);
        var folder = await settings.GetSettingAsync(DefaultFolderKey);

        try
        {
            await bridge.StartAsync(port, key, folder);
            return bridge.IsRunning;
        }
        catch
        {
            return false;
        }
    }
}
