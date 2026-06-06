namespace WinWork.Core.Utils;

/// <summary>
/// Pure helpers for identifying and naming web-browser processes.
/// Lives in Core so it can be unit-tested without a WPF dependency.
/// </summary>
public static class BrowserProcessHelper
{
    // Every Electron/CEF app (VS Code, Slack, Discord, Teams, Spotify, …) uses the same
    // Chrome_WidgetWin_1 window class. Matching on class name alone makes those apps show
    // up as browser tabs and forces expensive UIA tree walks on their accessibility trees.
    // This allowlist restricts enumeration to real web-browser processes only.
    private static readonly HashSet<string> _knownBrowserProcessNames =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "chrome",    // Google Chrome
            "msedge",    // Microsoft Edge
            "brave",     // Brave
            "opera",     // Opera / Opera GX
            "vivaldi",   // Vivaldi
            "chromium",  // Chromium
            "thorium",   // Thorium
        };

    public static IReadOnlyCollection<string> KnownBrowserProcessNames => _knownBrowserProcessNames;

    /// <summary>Returns true only when <paramref name="processName"/> belongs to a real web browser.</summary>
    public static bool IsBrowserProcess(string? processName) =>
        !string.IsNullOrEmpty(processName) && _knownBrowserProcessNames.Contains(processName);

    /// <summary>Maps a browser process name to a human-readable browser label.</summary>
    public static string MapBrowserName(string? processName) =>
        processName?.ToLowerInvariant() switch
        {
            "msedge"   => "Edge",
            "brave"    => "Brave",
            "opera"    => "Opera",
            "vivaldi"  => "Vivaldi",
            "chromium" => "Chromium",
            "thorium"  => "Thorium",
            _          => "Chrome",
        };
}
